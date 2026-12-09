-- M2 Booking Core – schema "booking" (docs/architecture/database.md §2.2, §3, §4)
-- Owner: Mürsel. Applied once at API startup; never edit after it is merged – add 002_… instead.

CREATE SCHEMA IF NOT EXISTS booking;

-- Lets a GiST index compare the uuid column with "=" next to the range column.
CREATE EXTENSION IF NOT EXISTS btree_gist;

-- One row for every lab reservation AND every appointment.
CREATE TABLE booking.reservations (
    id          uuid         NOT NULL,
    kind        varchar(12)  NOT NULL,
    resource_id uuid         NOT NULL,  -- lab.resources.id (LAB) or office_hours.slots.id (APPOINTMENT)
    owner_id    uuid         NOT NULL,  -- identity.users.id
    period      tstzrange    NOT NULL,  -- half-open [start, end)
    purpose     varchar(500),
    status      varchar(12)  NOT NULL,
    created_at  timestamptz  NOT NULL DEFAULT now(),

    CONSTRAINT pk_reservations PRIMARY KEY (id),
    CONSTRAINT ck_reservations_kind   CHECK (kind IN ('LAB', 'APPOINTMENT')),
    CONSTRAINT ck_reservations_status CHECK (status IN ('PENDING', 'APPROVED', 'REJECTED', 'CANCELLED', 'CHECKED_IN', 'COMPLETED')),
    CONSTRAINT ck_reservations_period CHECK (NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)),

    -- The most important rule of the system: no two ACTIVE reservations on the same
    -- bookable key with overlapping time, even for requests that arrive at the same moment.
    -- A violation raises SQLSTATE 23P01, which the API returns as 409 SLOT_UNAVAILABLE.
    CONSTRAINT no_overlapping_active_reservations EXCLUDE USING gist (
        resource_id WITH =,
        period      WITH &&
    ) WHERE (status IN ('PENDING', 'APPROVED', 'CHECKED_IN'))
);

CREATE INDEX ix_reservations_owner_start ON booking.reservations (owner_id, lower(period));
CREATE INDEX ix_reservations_kind_status ON booking.reservations (kind, status);

-- Append-only history: one row per transition, including creation (from_status = NULL).
CREATE TABLE booking.status_changes (
    id             bigint       GENERATED ALWAYS AS IDENTITY,
    reservation_id uuid         NOT NULL,
    from_status    varchar(12),
    to_status      varchar(12)  NOT NULL,
    changed_by     uuid         NOT NULL,  -- identity.users.id
    changed_at     timestamptz  NOT NULL DEFAULT now(),
    reason         varchar(500),

    CONSTRAINT pk_status_changes PRIMARY KEY (id),
    CONSTRAINT fk_status_changes_reservation FOREIGN KEY (reservation_id)
        REFERENCES booking.reservations (id) ON DELETE CASCADE,
    CONSTRAINT ck_status_changes_to_status CHECK (to_status IN ('PENDING', 'APPROVED', 'REJECTED', 'CANCELLED', 'CHECKED_IN', 'COMPLETED'))
);

CREATE INDEX ix_status_changes_reservation ON booking.status_changes (reservation_id, changed_at);
