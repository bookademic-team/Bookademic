-- M4 Office Hours – US-19 (#23) GET /appointments/incoming?date=. Owner: Emir.
-- The query finds the host's slots of one day (ix_slots_host_start) and then their appointments by slot_id.
-- Applied once at API startup; never edit after it is merged – add 004_… instead.

CREATE INDEX ix_appointments_slot ON office_hours.appointments (slot_id);
