using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bookademic.Api.Infrastructure;

/// <summary>
/// Retro R3 (Sprint 3): enum values are accepted only by name, as the OpenAPI contract lists them, everywhere.
/// <list type="bullet">
/// <item>JSON bodies: <c>JsonStringEnumConverter(allowIntegerValues: false)</c>, so <c>"type": 7</c> is 400.</item>
/// <item>Query and route values: <see cref="StrictEnumModelBinder"/>, so <c>?status=7</c> or <c>?status=0</c> is 400.</item>
/// </list>
/// Before this, ASP.NET Core bound any number to an enum, an undefined one too, and every story had to check it
/// itself (#110, #115, #117, #124). Names stay case-insensitive (<c>?status=pending</c> works).
/// </summary>
public static class StrictEnumBinding
{
    public static IMvcBuilder AddStrictEnums(this IMvcBuilder mvc) => mvc
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(CreateJsonConverter()))
        .AddMvcOptions(o => o.ModelBinderProviders.Insert(0, new StrictEnumModelBinderProvider()));

    public static JsonConverter CreateJsonConverter() => new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false);

    /// <summary>True only for the name of a defined member (case-insensitive); numbers are never accepted.</summary>
    public static bool TryParseName(Type enumType, string value, out object? result)
    {
        result = null;
        var text = value.Trim();
        // Enum.TryParse would also accept "7" and "DEVICE,ROOM" (a combination), so only one plain name passes.
        if (text.Length == 0 || char.IsDigit(text[0]) || text[0] is '-' or '+' || text.Contains(','))
            return false;
        if (!Enum.TryParse(enumType, text, ignoreCase: true, out var parsed) || !Enum.IsDefined(enumType, parsed!))
            return false;
        result = parsed;
        return true;
    }
}

/// <summary>Uses <see cref="StrictEnumModelBinder"/> for every enum and nullable enum that is not read from the body.</summary>
public sealed class StrictEnumModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var type = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        return type.IsEnum ? new StrictEnumModelBinder(type) : null;
    }
}

public sealed class StrictEnumModelBinder(Type enumType) : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext context)
    {
        var values = context.ValueProvider.GetValue(context.ModelName);
        if (values == ValueProviderResult.None)
            return Task.CompletedTask; // not sent: [Required] or the default value decides

        context.ModelState.SetModelValue(context.ModelName, values);
        var value = values.FirstValue;
        if (string.IsNullOrWhiteSpace(value))
        {
            if (Nullable.GetUnderlyingType(context.ModelType) is not null)
                context.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }

        if (StrictEnumBinding.TryParseName(enumType, value, out var result))
        {
            context.Result = ModelBindingResult.Success(result);
            return Task.CompletedTask;
        }

        context.ModelState.TryAddModelError(context.ModelName,
            $"The value '{value}' is not valid for {context.ModelName}. Use one of: {string.Join(", ", Enum.GetNames(enumType))}.");
        context.Result = ModelBindingResult.Failed();
        return Task.CompletedTask;
    }
}
