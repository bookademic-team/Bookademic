-- M1 Identity – table identity.notifications (docs/architecture/database.md §2.1). Owner: Mehmet (US-04).
-- Rows are written by the event handlers in Events/ (ADR-0003); GET /notifications reads them.
-- Applied once at API startup; never edit after it is merged – add a new file instead.

CREATE TABLE identity.notifications (
    id             uuid         NOT NULL,
    user_id        uuid         NOT NULL,
    type           varchar(30)  NOT NULL,
    message        varchar(500) NOT NULL,
    reservation_id uuid         NULL,      -- logical ref → booking.reservations.id (no FK across schemas)
    read           boolean      NOT NULL DEFAULT false,
    created_at     timestamptz  NOT NULL DEFAULT now(),

    CONSTRAINT pk_notifications PRIMARY KEY (id),
    CONSTRAINT fk_notifications_user FOREIGN KEY (user_id) REFERENCES identity.users (id) ON DELETE CASCADE,
    CONSTRAINT ck_notifications_type CHECK (type IN ('RESERVATION_APPROVED', 'RESERVATION_REJECTED', 'RESERVATION_CANCELLED',
                                                     'OFFICE_HOUR_CANCELLED', 'APPOINTMENT_REDIRECTED', 'TRAINING_GRANTED'))
);

-- GET /notifications: the caller's rows, newest first (FR-M1-08).
CREATE INDEX ix_notifications_user_created ON identity.notifications (user_id, created_at DESC);
