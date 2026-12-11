-- M4 Office Hours – US-18 (#22) appointments: the M4 extension of an APPOINTMENT reservation.
-- Columns and constraints: docs/architecture/database.md §2.4 and §5. Owner: Emir.
-- Applied once at API startup; never edit after it is merged – add 003_… instead.
-- status, starts_at and ends_at are NOT here: they are read from booking.reservations (single source of truth).

CREATE TABLE office_hours.appointments (
    id                     uuid          NOT NULL,  -- same value as booking.reservations.id (1:1)
    slot_id                uuid          NOT NULL,
    host_id                uuid          NOT NULL,  -- identity.users.id (logical reference, no FK across modules)
    student_id             uuid          NOT NULL,  -- identity.users.id (logical reference)
    topic                  varchar(500)  NOT NULL,
    related_reservation_id uuid,                    -- US-22 help appointment (logical reference)
    created_at             timestamptz   NOT NULL DEFAULT now(),

    CONSTRAINT pk_appointments PRIMARY KEY (id),
    CONSTRAINT fk_appointments_slot FOREIGN KEY (slot_id)
        REFERENCES office_hours.slots (id),
    CONSTRAINT ck_appointments_topic CHECK (char_length(btrim(topic)) BETWEEN 10 AND 500)
);

-- GET /appointments/incoming (US-19)
CREATE INDEX ix_appointments_host ON office_hours.appointments (host_id, created_at);
-- GET /appointments/my and the daily limit check (US-18)
CREATE INDEX ix_appointments_student ON office_hours.appointments (student_id);
