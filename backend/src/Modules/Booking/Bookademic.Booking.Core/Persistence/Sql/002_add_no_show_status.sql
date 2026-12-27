-- ADR-0008: separate NO_SHOW status for APPROVED lab reservations that were never checked in.
-- 001 is never edited (ADR-0007 rule 3), so both CHECK constraints are replaced here.
-- NO_SHOW is not in the EXCLUDE constraint's active list (PENDING, APPROVED, CHECKED_IN): a no-show frees the device.

ALTER TABLE booking.reservations DROP CONSTRAINT ck_reservations_status;
ALTER TABLE booking.reservations ADD CONSTRAINT ck_reservations_status
    CHECK (status IN ('PENDING', 'APPROVED', 'REJECTED', 'CANCELLED', 'CHECKED_IN', 'COMPLETED', 'NO_SHOW'));

ALTER TABLE booking.status_changes DROP CONSTRAINT ck_status_changes_to_status;
ALTER TABLE booking.status_changes ADD CONSTRAINT ck_status_changes_to_status
    CHECK (to_status IN ('PENDING', 'APPROVED', 'REJECTED', 'CANCELLED', 'CHECKED_IN', 'COMPLETED', 'NO_SHOW'));
