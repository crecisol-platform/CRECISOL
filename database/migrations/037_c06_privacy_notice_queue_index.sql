-- Actor/member-scoped ordered seek; no authority, seed or grant changes.
-- Apply to the isolated C06-11 resolution source schema only.
CREATE INDEX ix_c06_pru_resolver_queue ON c06_privacy_resolution_authority
 (tenant_id,resolver_account_id,resolver_membership_id,request_id,revision);
