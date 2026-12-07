-- C06-11: expand only the registered delegation role identifier, never the
-- C05 identity membership role or any effective action.
ALTER TABLE c06_delegation_role
 DROP CHECK ck_c06_dr_code,
 ADD CONSTRAINT ck_c06_dr_custom_code CHECK (role_code IN ('tenant-staff','tenant-viewer','tenant-branch-manager') OR
      (CHAR_LENGTH(role_code) BETWEEN 16 AND 38 AND LEFT(role_code,14)='tenant-custom-'
       AND ASCII(SUBSTRING(role_code,15,1)) BETWEEN 97 AND 122
       AND NOT REGEXP_LIKE(SUBSTRING(role_code,15),'[^a-z0-9]','c')));
