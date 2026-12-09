-- US-11 (#15) – devices and rooms of the lab catalogue (docs/architecture/database.md §2.3). Owner: Melih.
-- Applied once at API startup; never edit after it is merged – add 002_… instead.

CREATE TABLE lab.resources (
    id                 uuid         NOT NULL,
    name               varchar(120) NOT NULL,
    type               varchar(10)  NOT NULL,   -- DEVICE or ROOM
    category           varchar(60)  NOT NULL,   -- e.g. Oscilloscope
    location           varchar(120) NOT NULL,
    serial_number      varchar(60),             -- optional, unique when present
    status             varchar(12)  NOT NULL DEFAULT 'AVAILABLE',
    maintenance_reason varchar(500),            -- set while in maintenance (US-16)

    CONSTRAINT pk_resources PRIMARY KEY (id),
    CONSTRAINT ck_resources_type   CHECK (type IN ('DEVICE', 'ROOM')),
    CONSTRAINT ck_resources_status CHECK (status IN ('AVAILABLE', 'MAINTENANCE')),
    -- Several NULLs are allowed in a UNIQUE column, so resources without a serial number never clash.
    -- A duplicate raises SQLSTATE 23505, which ResourceService returns as 409 DUPLICATE_SERIAL_NUMBER.
    CONSTRAINT uq_resources_serial_number UNIQUE (serial_number)
);

-- Catalogue filters of US-12 (p95 < 200 ms on 500 records).
CREATE INDEX ix_resources_type_category ON lab.resources (type, category);
