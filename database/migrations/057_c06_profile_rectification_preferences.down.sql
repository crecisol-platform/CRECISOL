-- Atomic incompatible downgrade must fail, never rewrite or delete history.
ALTER TABLE c06_privacy_profile_rectification_replacement
 DROP CHECK ck_c06_prreplace_envelope_v2,
 ADD CONSTRAINT ck_c06_prreplace_envelope CHECK(OCTET_LENGTH(replacement_envelope)=285
   AND SUBSTRING(replacement_envelope,1,1)=X'01');
