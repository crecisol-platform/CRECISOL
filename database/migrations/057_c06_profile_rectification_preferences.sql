-- Preserve immutable v1 name envelopes and allow the fixed-length authenticated v2 preference format.
ALTER TABLE c06_privacy_profile_rectification_replacement
 DROP CHECK ck_c06_prreplace_envelope,
 ADD CONSTRAINT ck_c06_prreplace_envelope_v2 CHECK(OCTET_LENGTH(replacement_envelope)=285
   AND SUBSTRING(replacement_envelope,1,1) IN (X'01',X'02'));
