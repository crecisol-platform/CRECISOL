-- Exact same identifier namespace for the existing immutable MFA intent.
ALTER TABLE c06_owner_role_confirmation
 DROP CHECK ck_c06_ourc_intent,
 ADD CONSTRAINT ck_c06_ourc_custom_intent CHECK ((role_code IN ('tenant-staff','tenant-viewer','tenant-branch-manager') OR
      (CHAR_LENGTH(role_code) BETWEEN 16 AND 38 AND LEFT(role_code,14)='tenant-custom-'
       AND ASCII(SUBSTRING(role_code,15,1)) BETWEEN 97 AND 122
       AND NOT REGEXP_LIKE(SUBSTRING(role_code,15),'[^a-z0-9]','c')))
 AND ((command_code=1 AND expected_revision=0) OR (command_code=2 AND expected_revision=1)));
