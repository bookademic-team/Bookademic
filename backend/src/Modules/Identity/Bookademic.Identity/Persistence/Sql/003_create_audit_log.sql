-- M1 Identity – table identity.audit_log (docs/architecture/database.md §2.1, FR-M1-06). Owner: Mehmet (US-03).
-- One row per role change: who changed whose role, from what to what, and when.
-- Applied once at API startup; never edit after it is merged – add a new file instead.

CREATE TABLE identity.audit_log (
    id             bigint       GENERATED ALWAYS AS IDENTITY,
    actor_id       uuid         NOT NULL,
    target_user_id uuid         NOT NULL,
    action         varchar(30)  NOT NULL,
    old_value      varchar(50),
    new_value      varchar(50),
    created_at     timestamptz  NOT NULL DEFAULT now(),

    CONSTRAINT pk_audit_log PRIMARY KEY (id),
    CONSTRAINT fk_audit_log_actor FOREIGN KEY (actor_id) REFERENCES identity.users (id),
    CONSTRAINT fk_audit_log_target FOREIGN KEY (target_user_id) REFERENCES identity.users (id)
);

-- "History of one user", newest first.
CREATE INDEX ix_audit_log_target ON identity.audit_log (target_user_id, created_at DESC);
