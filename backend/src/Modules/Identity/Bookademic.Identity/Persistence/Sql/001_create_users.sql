-- M1 Identity – table identity.users (docs/architecture/database.md §2.1). Owner: Mehmet (US-01).
-- Applied once at API startup; never edit after it is merged – add a new file instead.

CREATE TABLE identity.users (
    id            uuid         NOT NULL,
    email         varchar(254) NOT NULL,  -- stored in lower case; school domain is checked in the API
    full_name     varchar(100) NOT NULL,
    password_hash text         NOT NULL,  -- ASP.NET Core PasswordHasher output; never returned by the API
    role          varchar(20)  NOT NULL DEFAULT 'STUDENT',
    created_at    timestamptz  NOT NULL DEFAULT now(),

    CONSTRAINT pk_users PRIMARY KEY (id),
    CONSTRAINT ck_users_email_lower CHECK (email = lower(email)),
    CONSTRAINT ck_users_full_name CHECK (char_length(full_name) >= 2),
    CONSTRAINT ck_users_role CHECK (role IN ('STUDENT', 'INSTRUCTOR', 'RESEARCH_ASSISTANT', 'SECRETARY', 'ADMIN'))
);

-- One account per e-mail, case-insensitive (FR-M1-02). A unique index on lower(email) instead of the
-- citext type: Npgsql loads its type list before this file runs, so a citext column could not be read
-- on the first start of a fresh database.
CREATE UNIQUE INDEX uq_users_email ON identity.users (lower(email));
