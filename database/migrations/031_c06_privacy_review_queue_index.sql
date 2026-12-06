-- Add only the actor-scoped queue index; no seed or privilege changes.
-- Apply exclusively to the isolated 029/030 schema in this phase.
CREATE INDEX ix_c06_pra_reviewer_queue ON c06_privacy_review_authority
 (tenant_id,reviewer_account_id,reviewer_membership_id,request_id,revision);
