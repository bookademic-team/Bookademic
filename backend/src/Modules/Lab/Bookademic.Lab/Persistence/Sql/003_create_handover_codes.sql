-- US-15 (#19) – one-time check-out code of an approved lab reservation (docs/architecture/database.md §2.3). Owner: Mirac.
-- Applied once at API startup; never edit after it is merged – add a file with the next number instead.

-- At most one code per reservation: issuing a new code replaces the old one.
CREATE TABLE lab.handover_codes (
    reservation_id  uuid         NOT NULL,            -- booking.reservations.id (no FK across modules, ADR-0001)
    code_hash       varchar(100) NOT NULL,            -- the 6-digit code itself is never stored (NFR-SEC-06)
    expires_at      timestamptz  NOT NULL,
    used_at         timestamptz,                      -- set at check-in; a used code is refused
    failed_attempts smallint     NOT NULL DEFAULT 0,  -- after 5 wrong attempts the code is refused (NFR-SEC-06)

    CONSTRAINT pk_handover_codes PRIMARY KEY (reservation_id),
    CONSTRAINT ck_handover_codes_failed_attempts CHECK (failed_attempts BETWEEN 0 AND 5)
);
