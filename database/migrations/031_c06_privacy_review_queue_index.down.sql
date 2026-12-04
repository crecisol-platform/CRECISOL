-- This reversal removes only a secondary index, not any review history.
DROP INDEX ix_c06_pra_reviewer_queue ON c06_privacy_review_authority;
