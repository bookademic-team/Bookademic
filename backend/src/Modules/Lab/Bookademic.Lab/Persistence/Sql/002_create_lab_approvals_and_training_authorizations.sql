-- US-06 (#10) – the two tables the lab eligibility check reads (docs/architecture/database.md §2.3). Owner: Mürsel.
-- Rows are written by US-13 (lab approvals, Melih) and US-14 (training authorizations, Melih).
-- Applied once at API startup; never edit after it is merged – add 003_… instead.

-- An instructor's permission for a student to use one device category until an end date.
-- "Active" is not stored: it is expires_on >= today, so it can never be out of date.
CREATE TABLE lab.lab_approvals (
    id              uuid        NOT NULL,
    student_id      uuid        NOT NULL,  -- identity.users.id (no FK across modules, ADR-0001)
    instructor_id   uuid        NOT NULL,  -- identity.users.id
    appointment_id  uuid        NOT NULL,  -- office_hours.appointments.id (the OFFICE_HOUR meeting)
    device_category varchar(60) NOT NULL,  -- same text as lab.resources.category
    expires_on      date        NOT NULL,
    created_at      timestamptz NOT NULL DEFAULT now(),

    CONSTRAINT pk_lab_approvals PRIMARY KEY (id),
    -- An approval that is already expired has no use (SRS C3). The API returns 400 before this is reached.
    CONSTRAINT ck_lab_approvals_expires_on CHECK (expires_on >= created_at::date)
);

-- Eligibility check before every lab reservation: "has this student an active approval for this category?"
CREATE INDEX ix_lab_approvals_student_category ON lab.lab_approvals (student_id, device_category, expires_on);

-- A research assistant's confirmation that a student completed the training for one device category.
CREATE TABLE lab.training_authorizations (
    id              uuid        NOT NULL,
    student_id      uuid        NOT NULL,  -- identity.users.id
    device_category varchar(60) NOT NULL,
    granted_by      uuid        NOT NULL,  -- identity.users.id (research assistant)
    appointment_id  uuid        NOT NULL,  -- office_hours.appointments.id (the TRAINING appointment)
    valid_until     date        NOT NULL,  -- end of the current semester
    created_at      timestamptz NOT NULL DEFAULT now(),

    CONSTRAINT pk_training_authorizations PRIMARY KEY (id),
    -- One training per student and category. A duplicate raises 23505 → 409 TRAINING_ALREADY_GRANTED (US-14).
    -- This UNIQUE index also serves the eligibility check (student_id, device_category).
    CONSTRAINT uq_training_authorizations_student_category UNIQUE (student_id, device_category),
    -- One training appointment produces at most one authorization.
    CONSTRAINT uq_training_authorizations_appointment UNIQUE (appointment_id)
);
