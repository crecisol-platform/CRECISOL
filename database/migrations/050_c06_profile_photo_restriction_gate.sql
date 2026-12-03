-- C06-11: schema capability for mandatory ordinary-photo enforcement.
-- Only install on a stopped, disposable schema with 049 present and the
-- matching backend. A visible generated constant cannot be toggled by a
-- profile writer. The 049 ledger remains the sole subject state.
ALTER TABLE c05_identity_scoped_profile
 ADD COLUMN c06_photo_restriction_gate_version TINYINT UNSIGNED
 GENERATED ALWAYS AS (1) VIRTUAL;
