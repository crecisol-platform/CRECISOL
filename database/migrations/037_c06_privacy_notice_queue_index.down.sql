-- Exclusive disposable maintenance. Remove only the derived projection.
-- Original source, proof, notice and review rows remain untouched.
DROP TRIGGER trg_c06_pru_queue_revoke;
DROP TRIGGER trg_c06_pru_queue_insert;
DROP TABLE c06_privacy_resolution_authority_head;
