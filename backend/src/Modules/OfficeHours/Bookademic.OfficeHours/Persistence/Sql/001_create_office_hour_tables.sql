-- M4 Office Hours – US-17 (#21) weekly office, support and training hours and their generated slots.
-- Columns and constraints: docs/architecture/database.md §2.4 and §4. Owner: Emir.
-- Applied once at API startup; never edit after it is merged – add 002_… instead.

CREATE TABLE office_hours.office_hour_schedules (
    id              uuid          NOT NULL,
    host_id         uuid          NOT NULL,  -- identity.users.id (INSTRUCTOR or RESEARCH_ASSISTANT)
    type            varchar(12)   NOT NULL,
    day_of_week     varchar(9)    NOT NULL,
    start_time      time          NOT NULL,  -- Europe/Istanbul wall-clock time
    end_time        time          NOT NULL,
    slot_minutes    smallint      NOT NULL,
    location        varchar(120)  NOT NULL,
    device_category varchar(60),
    active          boolean       NOT NULL DEFAULT true,

    CONSTRAINT pk_office_hour_schedules PRIMARY KEY (id),
    CONSTRAINT ck_office_hour_schedules_type CHECK (type IN ('OFFICE_HOUR', 'SUPPORT', 'TRAINING')),
    CONSTRAINT ck_office_hour_schedules_day_of_week CHECK (day_of_week IN
        ('MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY', 'SUNDAY')),
    CONSTRAINT ck_office_hour_schedules_time CHECK (end_time > start_time),
    CONSTRAINT ck_office_hour_schedules_slot_minutes CHECK (slot_minutes BETWEEN 10 AND 120),
    CONSTRAINT ck_office_hour_schedules_training_category CHECK (type <> 'TRAINING' OR device_category IS NOT NULL)
);

-- Overlap check (409 SCHEDULE_OVERLAP) and GET /office-hours?hostId=
CREATE INDEX ix_office_hour_schedules_host_day ON office_hours.office_hour_schedules (host_id, day_of_week);

-- One bookable slot per slot length; an appointment is a booking.reservations row with resource_id = slots.id.
CREATE TABLE office_hours.slots (
    id            uuid          NOT NULL,
    schedule_id   uuid          NOT NULL,
    host_id       uuid          NOT NULL,  -- copied from the schedule for fast queries
    type          varchar(12)   NOT NULL,  -- copied from the schedule
    starts_at     timestamptz   NOT NULL,
    ends_at       timestamptz   NOT NULL,
    cancelled_at  timestamptz,             -- set by a day cancellation (US-20)
    cancel_reason varchar(500),

    CONSTRAINT pk_slots PRIMARY KEY (id),
    CONSTRAINT fk_slots_schedule FOREIGN KEY (schedule_id)
        REFERENCES office_hours.office_hour_schedules (id) ON DELETE CASCADE,
    CONSTRAINT uq_slots_schedule_start UNIQUE (schedule_id, starts_at),
    CONSTRAINT ck_slots_type CHECK (type IN ('OFFICE_HOUR', 'SUPPORT', 'TRAINING')),
    CONSTRAINT ck_slots_period CHECK (ends_at > starts_at)
);

CREATE INDEX ix_slots_host_start ON office_hours.slots (host_id, starts_at);
