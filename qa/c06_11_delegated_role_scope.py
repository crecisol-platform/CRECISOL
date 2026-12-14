#!/usr/bin/env python3
"""C06-11 delegation policy and persistence slice: exact source scope, never a certificate."""
import os
import json
import subprocess
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
BASE="076118ab5370e1fcbc7bfe0f1caefe07a664365b"
PATHS=frozenset(["backend/src/Crecisol.Domain/Authorization/C06ScopedRoleDelegationPolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/Program.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj","docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md",".github/workflows/c06-11-delegated-role-policy.yml","qa/c06_11_delegated_role_scope.py","qa/c06_02_role_model_audit.py","database/migrations/024_c06_delegated_role_ledger.sql","database/migrations/024_c06_delegated_role_ledger.down.sql","database/tests/c06_11_delegated_role_mysql.sh","qa/c06_07_privacy_scope.py","qa/c06_08_query_scope.py","qa/c06_09_delivery_scope.py","qa/c06_10_offensive_scope.py","qa/c06_07_privacy_audits.py","qa/c06_09_delivery_audits.py","qa/c06_10_offensive_audits.py","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06DelegationLedger.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj","backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Delegation.cs","backend/src/Crecisol.Application/Identity/C06DelegationPreparation.cs","database/migrations/025_c06_delegation_confirmation.sql","database/migrations/025_c06_delegation_confirmation.down.sql","backend/tests/Crecisol.C06Delegation.FlowTests/Program.cs","backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj","qa/c06_03_context_audits.py","qa/c06_04_abac_audits.py","qa/c06_05_stepup_audits.py","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegatedRead.cs","database/migrations/026_c06_delegation_authority.sql","database/migrations/026_c06_delegation_authority.down.sql","qa/c05_sha1_exclusive_audits.py","backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs","backend/src/Crecisol.Api/Contracts/C06DelegationHttpContract.cs","docs/c06/C06_11_CATALOGO_DELEGACION_V1.json","qa/c06_01_permissions_catalog_audit.py","backend/tests/Crecisol.C06Delegation.FlowTests/DelegationWireFixture.cs","qa/c06_06_exceptional_scope.py","backend/src/Crecisol.Application/Identity/C06DelegationInspection.cs","docs/c06/C06_11_CATALOGO_DELEGACION_V2.json","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegationCatalog.cs","backend/src/Crecisol.Application/Identity/C06DelegationCatalog.cs","docs/c06/C06_11_CATALOGO_DELEGACION_V3.json","frontend/src/app/identity/identity-api.service.ts","frontend/src/app/identity/delegation-client.model.ts","frontend/src/app/pages/delegation-editor.component.ts","frontend/src/app/pages/delegation-editor.component.html","frontend/src/app/pages/delegation-editor.component.css","frontend/src/app/pages/identity-flow-views.component.ts","frontend/src/app/pages/identity-workspace.component.html","frontend/tests/c06-delegation-editor.spec.ts","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyRequests.cs","backend/src/Crecisol.Domain/Authorization/C06PrivacyRequestPolicy.cs","backend/src/Crecisol.Application/Identity/C06PrivacyRequestContracts.cs","backend/src/Crecisol.Api/Contracts/C06PrivacyRequestHttpContract.cs","database/migrations/027_c06_privacy_requests.sql","database/migrations/027_c06_privacy_requests.down.sql","docs/c06/C06_11_CATALOGO_PRIVACIDAD_V1.json","backend/tests/Crecisol.C06Delegation.FlowTests/PrivacyRequestFixture.cs","frontend/src/app/identity/privacy-request-client.model.ts","frontend/src/app/pages/privacy-requests.component.ts","frontend/src/app/pages/privacy-requests.component.html","frontend/src/app/pages/privacy-requests.component.css","frontend/tests/c06-privacy-requests.spec.ts","database/migrations/028_c06_delegation_cycle_head.sql","database/migrations/028_c06_delegation_cycle_head.down.sql","qa/c06_08_query_audits.py","qa/c06_06_exceptional_audits.py","database/migrations/029_c06_privacy_review_ledger.sql","database/migrations/029_c06_privacy_review_ledger.down.sql","database/tests/c06_11_privacy_review_fixture.sh","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06PrivacyReviewLedger.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/PrivacyReviewWriterFixture.cs","database/migrations/030_c06_privacy_review_confirmation.sql","database/migrations/030_c06_privacy_review_confirmation.down.sql","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyReview.cs","backend/tests/Crecisol.C06Delegation.FlowTests/PrivacyReviewMfaFixture.cs","database/tests/c06_11_privacy_review_mfa_fixture.sh","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyReviewCatalog.cs","backend/src/Crecisol.Api/Contracts/C06PrivacyReviewHttpContract.cs","database/migrations/031_c06_privacy_review_queue_index.sql","database/migrations/031_c06_privacy_review_queue_index.down.sql","docs/c06/C06_11_CATALOGO_REVISION_PRIVACIDAD_V1.json","frontend/src/app/identity/privacy-review-client.model.ts","frontend/src/app/pages/privacy-review.component.ts","frontend/src/app/pages/privacy-review.component.html","frontend/src/app/pages/privacy-review.component.css","frontend/tests/c06-privacy-review.spec.ts","database/tests/c06_04_abac_mysql.sh","docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json","backend/src/Crecisol.Domain/Authorization/C06PrivacyResolutionPolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/PrivacyResolutionContracts.cs","database/migrations/032_c06_privacy_resolution_evidence.sql","database/migrations/032_c06_privacy_resolution_evidence.down.sql","database/tests/c06_11_privacy_resolution_sources_fixture.sh","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06PrivacyResolutionSources.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/PrivacyResolutionSourcesFixture.cs","database/migrations/033_c06_privacy_notice.sql","database/migrations/033_c06_privacy_notice.down.sql","database/tests/c06_11_privacy_notice_fixture.sh","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyNotice.cs","backend/tests/Crecisol.C06Delegation.FlowTests/PrivacyNoticeFixture.cs","backend/src/Crecisol.Api/Contracts/C06PrivacyNoticeHttpContract.cs","docs/c06/C06_11_CATALOGO_AVISOS_PRIVACIDAD_V1.json","frontend/src/app/identity/privacy-notice-client.model.ts","backend/src/Crecisol.Domain/Authorization/C06OwnerAdministrationPolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/OwnerAdministrationContracts.cs","qa/c05_operational_flow_e2e.mjs","database/migrations/034_c06_owner_authority_sources.sql","database/migrations/034_c06_owner_authority_sources.down.sql","database/tests/c06_11_owner_authority_sources_fixture.sh","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06OwnerAuthoritySources.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/OwnerAuthoritySourcesFixture.cs","database/migrations/035_c06_owner_role_transition.sql","database/migrations/035_c06_owner_role_transition.down.sql","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerRoles.cs","backend/tests/Crecisol.C06Delegation.FlowTests/OwnerRoleFlowFixture.cs","database/tests/c06_11_owner_role_flow_fixture.sh","backend/src/Crecisol.Domain/Authorization/C06SubordinateCeilingUsePolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/SubordinateCeilingUseContracts.cs","database/migrations/036_c06_owner_ceiling_transition.sql","database/migrations/036_c06_owner_ceiling_transition.down.sql","database/tests/c06_11_owner_ceiling_storage_fixture.sh","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06SubordinateCeilingSources.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/SubordinateCeilingSourcesFixture.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerCeilings.cs"])
PATHS=PATHS | {"backend/tests/Crecisol.C06Delegation.FlowTests/OwnerCeilingFlowFixture.cs","database/tests/c06_11_owner_ceiling_flow_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Application/Identity/C06OwnerAdministrationContracts.cs","backend/src/Crecisol.Api/Contracts/C06OwnerAdminHttpContract.cs","docs/c06/C06_11_CATALOGO_ADMIN_PROPIETARIO_V1.json"}
PATHS=PATHS | {"frontend/src/app/pages/owner-role-editor.component.ts","frontend/src/app/pages/owner-role-editor.component.html","frontend/src/app/pages/owner-ceiling-editor.component.ts","frontend/src/app/pages/owner-ceiling-editor.component.html"}
PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyNoticeWriteHttpContract.cs","docs/c06/C06_11_CATALOGO_PUBLICACION_AVISOS_V1.json"}
PATHS=PATHS | {"database/migrations/037_c06_privacy_notice_queue_index.sql","database/migrations/037_c06_privacy_notice_queue_index.down.sql"}
PATHS=PATHS | {"backend/src/Crecisol.Domain/Authorization/C06RootGovernancePolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/RootGovernanceContracts.cs"}
PATHS=PATHS | {"database/migrations/038_c06_root_governance_sources.sql","database/migrations/038_c06_root_governance_sources.down.sql","database/tests/c06_11_root_governance_sources_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceSources.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/RootGovernanceSourcesFixture.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06RootIntentCommitment.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/RootIntentCommitmentContracts.cs"}
PATHS=PATHS | {"database/migrations/039_c06_root_policy_revision.sql","database/migrations/039_c06_root_policy_revision.down.sql","database/tests/c06_11_root_policy_fixture.sh","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootPolicySource.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/RootPolicySourceFixture.cs"}
PATHS=PATHS | {"database/migrations/040_c06_root_mfa_evidence.sql","database/migrations/040_c06_root_mfa_evidence.down.sql"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootMfaProofLedger.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/RootMfaProofFixture.cs","database/tests/c06_11_root_mfa_proof_fixture.sh"}
PATHS=PATHS | {"database/migrations/041_c06_root_governance_event.sql","database/migrations/041_c06_root_governance_event.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceWriter.cs"}
PATHS=PATHS | {"database/migrations/042_c06_privacy_profile_access.sql","database/migrations/042_c06_privacy_profile_access.down.sql","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyProfileAccess.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Domain/Authorization/C06ProfileRectificationPolicy.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoMinimizationPolicy.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoRestrictionPolicy.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionTerminal.cs"}
PATHS=PATHS | {"database/migrations/049_c06_profile_photo_restriction_execution.sql","database/migrations/049_c06_profile_photo_restriction_execution.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionState.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/ProfilePhotoRestrictionStateFixture.cs","database/tests/c06_11_profile_photo_restriction_execution_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionCommitment.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionSources.cs","database/migrations/048_c06_profile_photo_restriction_source.sql","database/migrations/048_c06_profile_photo_restriction_source.down.sql","database/tests/c06_11_profile_photo_restriction_source_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationCommitment.cs"}
PATHS=PATHS | {"database/migrations/046_c06_profile_photo_minimization_source.sql","database/migrations/046_c06_profile_photo_minimization_source.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationSources.cs","database/tests/c06_11_profile_photo_minimization_source_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationWriter.cs"}
PATHS=PATHS | {"database/migrations/047_c06_profile_photo_minimization_execution.sql","database/migrations/047_c06_profile_photo_minimization_execution.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationTerminal.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationCommitment.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationReplacementEnvelope.cs"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationProfileCodec.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationWriter.cs"}
PATHS=PATHS | {"database/migrations/044_c06_profile_rectification_replacement.sql","database/migrations/044_c06_profile_rectification_replacement.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationReplacementSources.cs"}
PATHS=PATHS | {"database/migrations/045_c06_profile_rectification_execution.sql","database/migrations/045_c06_profile_rectification_execution.down.sql"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationTerminal.cs","backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationKeys.cs","backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs","database/tests/c06_11_profile_rectification_flow_fixture.sh"}
PATHS=PATHS | {"database/migrations/043_c06_profile_rectification_source.sql","database/migrations/043_c06_profile_rectification_source.down.sql","database/tests/c06_11_profile_rectification_source_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationSources.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/ProfileRectificationSourcesFixture.cs"}

PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileAccessHttpContract.cs","docs/c06/C06_11_CATALOGO_ACCESO_PERFIL_V1.json"}

PATHS=PATHS | {"frontend/src/app/identity/privacy-profile-access-client.model.ts"}

PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileResolverHttpContract.cs","docs/c06/C06_11_CATALOGO_RESOLUTOR_PERFIL_V1.json"}

def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True).strip()
def need(ok,why):
    if not ok:
        raise AssertionError("C06-11 DELEGATION NO-GO: "+why)
POST_INTEGRATION_BASE="55cc1cdb30e30f5674bede324798d1ef0b35c7b2"
POST_INTEGRATION_ADDED=frozenset(["database/migrations/054_c06_privacy_independent_authority.sql","database/migrations/054_c06_privacy_independent_authority.down.sql","database/migrations/055_c06_custom_role_registry.sql","database/migrations/055_c06_custom_role_registry.down.sql","database/migrations/056_c06_custom_role_confirmation.sql","database/migrations/056_c06_custom_role_confirmation.down.sql","database/migrations/057_c06_profile_rectification_preferences.sql","database/migrations/057_c06_profile_rectification_preferences.down.sql"])
PATHS=PATHS | POST_INTEGRATION_ADDED
POST_INTEGRATION_PATHS=frozenset(["qa/c06_11_delegated_role_scope.py",".github/workflows/c06-11-delegated-role-policy.yml","docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md","database/tests/c06_11_root_mfa_proof_fixture.sh","frontend/src/app/identity/privacy-notice-client.model.ts","frontend/src/app/pages/privacy-requests.component.ts","frontend/src/app/pages/privacy-requests.component.html","frontend/tests/c06-privacy-requests.spec.ts","backend/src/Crecisol.Domain/Authorization/C06PrivacyResolutionPolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/PrivacyResolutionContracts.cs","backend/src/Crecisol.Domain/Authorization/C06ScopedRoleDelegationPolicy.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/Program.cs","database/tests/c06_11_privacy_resolution_sources_fixture.sh","database/migrations/054_c06_privacy_independent_authority.sql","database/migrations/054_c06_privacy_independent_authority.down.sql","backend/src/Crecisol.Domain/Authorization/C06OwnerAdministrationPolicy.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerRoles.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegatedRead.cs","backend/src/Crecisol.Api/Contracts/C06OwnerAdminHttpContract.cs","backend/src/Crecisol.Api/Contracts/C06DelegationHttpContract.cs","backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs","backend/tests/Crecisol.C06Delegation.ContractsTests/OwnerAdministrationContracts.cs","backend/tests/Crecisol.C06Delegation.FlowTests/Program.cs","backend/tests/Crecisol.C06Delegation.FlowTests/OwnerRoleFlowFixture.cs","frontend/src/app/identity/delegation-client.model.ts","frontend/src/app/identity/identity-api.service.ts","frontend/src/app/pages/owner-role-editor.component.ts","frontend/src/app/pages/owner-role-editor.component.html","frontend/tests/c06-delegation-editor.spec.ts","database/tests/c06_11_delegated_role_mysql.sh","database/tests/c06_11_owner_role_flow_fixture.sh","docs/c06/C06_11_CATALOGO_ADMIN_PROPIETARIO_V1.json","database/migrations/055_c06_custom_role_registry.sql","database/migrations/055_c06_custom_role_registry.down.sql","database/migrations/056_c06_custom_role_confirmation.sql","database/migrations/056_c06_custom_role_confirmation.down.sql","docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json","backend/src/Crecisol.Domain/Authorization/C06ProfileRectificationPolicy.cs","backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationReplacementEnvelope.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationReplacementSources.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationWriter.cs","backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs","database/tests/c06_11_profile_rectification_flow_fixture.sh","database/tests/c06_11_privacy_notice_fixture.sh","database/migrations/057_c06_profile_rectification_preferences.sql","database/migrations/057_c06_profile_rectification_preferences.down.sql"])

def privileged_client_context(client, name, successor):
    # Historical candidates retain their original textual predicate. The
    # reviewed successor must prove the complete shared guard, not a comment
    # or the presence of a single comparison anywhere in the client.
    if not successor:
        return "context!==this.delegationContext()" in client
    routes={"delegationPost":"'delegation/'+operation",
            "privacyDecisionPost":"'privacy/'+scope+'/'+operation"}
    if name not in routes:
        return False
    def body(marker):
        if client.count(marker)!=1:
            return ""
        tail=client.split(marker,1)[1]
        if "\n  }" not in tail or "{" not in tail:
            return ""
        return "".join(tail.split("\n  }",1)[0].split("{",1)[1].split())
    guard=body("\n  private captureContext(): () => boolean ")
    expected_guard="".join("""{
        const revision = this.sessionRevision, context = this.delegationContext();
        const csrf = this.csrfValue, state = this.state(), challenge = this.challengeValue;
        return () => revision === this.sessionRevision && context === this.delegationContext() &&
          csrf === this.csrfValue && state === this.state() && challenge === this.challengeValue;
    """.split())[1:]
    expected_body=("constcurrent=this.captureContext();"
        "if(this.state()!=='authenticated')thrownewError('identity_unavailable');"
        "constresponse=awaitthis.post<unknown>("+routes[name]+",body);"
        "if(!current()||this.state()!=='authenticated')thrownewError('identity_unavailable');"
        "returnresponse;")
    return guard==expected_guard and body("\n  private async "+name+"(")==expected_body


def verify_successor_context_mutations(client):
    # Keep the negative oracle on the two exact methods tested by C06-11.
    markers=("revision === this.sessionRevision","context === this.delegationContext()",
             "csrf === this.csrfValue","state === this.state()","challenge === this.challengeValue")
    guard_start=client.index("\n  private captureContext(): () => boolean {")
    guard_end=client.index("\n  }",guard_start)+4
    guard=client[guard_start:guard_end]
    for name in ("delegationPost","privacyDecisionPost"):
        need(privileged_client_context(client,name,True),"successor context guard "+name)
        for marker in markers:
            need(guard.count(marker)==1,"unique context invariant "+marker)
            changed=client[:guard_start]+guard.replace(marker,"true",1)+client[guard_end:]
            need(not privileged_client_context(changed,name,True),"missing context comparison accepted "+name+" "+marker)
        start=client.index("\n  private async "+name+"(")
        end=client.index("\n  }",start)+4
        method=client[start:end]
        for marker in ("const current=this.captureContext();","!current()","this.state()!=='authenticated'"):
            need(marker in method,"unique reviewed guard site "+name)
            changed=client[:start]+method.replace(marker,"false",1)+client[end:]
            need(not privileged_client_context(changed,name,True),"missing method guard accepted "+name+" "+marker)
    print("PASS C06-11: 16 successor context guard mutations rejected")


def require_exact(paths):
    if "docs/c07/C07_06_I03_PREPARACION.md" in paths:
        from c07_06_image_successor_scope import require_current_paths
        return require_current_paths(paths)
    if "docs/c07/C07_06_I02_SAST.md" in paths:
        from c07_06_i02_regression_scope import require_current_paths
        return require_current_paths(paths)
    if "docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md" in paths:
        from c07_03_i19_scope import require_current_paths
        require_current_paths(paths)
        return paths
    if "docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md" in paths:
        from c07_03_i16_scope import require_current_paths
        require_current_paths(paths)
        return paths
    if "docs/c07/C07_03_I10_FRONTERA_HTTP.md" in paths:
        from c07_03_i10_scope import require_current
        return require_current(paths)
    if "docs/c07/C07_03_I03_SESION_INCIDENTES.md" in paths:
        from c07_03_i03_scope import require_successor
        return require_successor(paths)
    actual=frozenset(paths)
    need(len(paths)==len(actual),"duplicate scope paths")
    if actual==PATHS:
        return paths
    # The #223 increment has already been integrated. A separate two-file
    # corrective is authorized only on this immutable merged baseline.
    # This handles actual POST pushes without treating them as PR events.
    corrective_base="0c67260b7350d87945169b6d717c77cd2c33d5e6"
    corrective_paths=frozenset(("qa/c06_11_delegated_role_scope.py",
        "docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md"))
    if actual==corrective_paths:
        event=os.environ.get("GITHUB_EVENT_NAME")
        if event=="pull_request":
            need(os.environ.get("GITHUB_BASE_REF")=="dev" and
                 git("rev-parse","origin/dev")==corrective_base and
                 git("merge-base","origin/dev","HEAD")==corrective_base,
                 "corrective PR must target the exact integrated #223 baseline")
        elif event=="push":
            need(os.environ.get("GITHUB_REF")=="refs/heads/dev" and
                 os.environ.get("GITHUB_SHA")==git("rev-parse","HEAD") and
                 git("rev-parse","HEAD^")==corrective_base,
                 "corrective POST must be the exact successor on dev")
            parents=git("rev-list","--parents","-n","1","HEAD").split()
            need(len(parents)==3 and
                 git("rev-parse","HEAD^{tree}")==git("rev-parse","HEAD^2^{tree}"),
                 "corrective merge must preserve the tested candidate tree")
        else:
            need(False,"corrective requires a dev PR or its integrated POST")
        need(git("rev-parse",corrective_base+"^{tree}")==git("rev-parse",
             "e54ef0d837958555445198f1e802382ddbc73652^{tree}"),
             "integrated #223 tree differs from the tested candidate")
        need(frozenset(git("diff","--name-only",corrective_base,"HEAD").splitlines())==actual,
             "corrective delta differs from the exact two-file scope")
        status=git("diff","--name-status","--no-renames",corrective_base,"HEAD").splitlines()
        need(len(status)==len(actual) and set(status)=={"M\t"+p for p in actual},
             "corrective may only modify the auditor and its design record")
        need(frozenset(git("diff","--name-only",BASE,"HEAD").splitlines())==PATHS,
             "corrective cumulative scope drift")
        return paths
    # This one reviewed validation PR follows the owner's explicit integration.
    # Keep the original full-history allowlist and accept only this exact delta
    # from the immutable integrated dev commit, never an arbitrary subset.
    need(actual==POST_INTEGRATION_PATHS,"scope drift: "+repr(sorted(actual ^ PATHS)))
    need(os.environ.get("GITHUB_EVENT_NAME")=="pull_request" and
         os.environ.get("GITHUB_BASE_REF")=="dev","post-integration validation must be a PR to dev")
    need(git("rev-parse","origin/dev")==POST_INTEGRATION_BASE and
         git("merge-base","origin/dev","HEAD")==POST_INTEGRATION_BASE,
         "post-integration base must match the approved integrated SHA")
    need(frozenset(git("diff","--name-only",POST_INTEGRATION_BASE,"HEAD").splitlines())==actual,
         "post-integration PR delta differs from the approved exact scope")
    status=git("diff","--name-status","--no-renames",POST_INTEGRATION_BASE,"HEAD").splitlines()
    need(len(status)==len(actual) and set(status)=={("A\t" if p in POST_INTEGRATION_ADDED else "M\t")+p for p in actual},
         "post-integration validation may modify approved files and add only the exact reviewed migration pairs")
    need(frozenset(git("diff","--name-only",BASE,"HEAD").splitlines())==PATHS,
         "post-integration cumulative scope differs from original C06-11 allowlist")
    return paths

# Precisely reviewed historical source edits only.
HISTORICAL_EDITS={
    "qa/c06_07_privacy_scope.py": [
        [
            "def require_exact(changed):\n",
            "def require_exact(changed):\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact as require_delegation\n        return require_delegation(changed)\n"
        ]
    ],
    "qa/c06_08_query_scope.py": [
        [
            "def require_exact(changed):\n",
            "def require_exact(changed):\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact as require_delegation\n        return require_delegation(changed)\n"
        ]
    ],
    "qa/c06_09_delivery_scope.py": [
        [
            "def require_exact(changed):\n",
            "def require_exact(changed):\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact as require_delegation\n        return require_delegation(changed)\n"
        ]
    ],
    "qa/c06_10_offensive_scope.py": [
        [
            "def require_exact(changed):\n",
            "def require_exact(changed):\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact as require_delegation\n        return require_delegation(changed)\n"
        ]
    ],
    "qa/c06_07_privacy_audits.py": [
        [
            "    end= \"3789224e49f3183563a7f8491a3b3101f161a6a1\" if any(p in changed for p in (\"docs/c06/C06_08_ESPECIFICACION.md\",\"docs/c06/C06_09_ESPECIFICACION.md\",\"docs/c06/C06_10_ESPECIFICACION.md\")) else \"HEAD\"",
            "    end= \"3789224e49f3183563a7f8491a3b3101f161a6a1\" if any(p in changed for p in (\"docs/c06/C06_08_ESPECIFICACION.md\",\"docs/c06/C06_09_ESPECIFICACION.md\",\"docs/c06/C06_10_ESPECIFICACION.md\",\"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\")) else \"HEAD\""
        ]
    ],
    "qa/c06_06_exceptional_audits.py": [
        [
            "def architecture():\n    scope()",
            "def audited_product_end():\n    # Preserve historical no-frontend/crypto edits while independently\n    # checking the exact authorized successor; live guards still use HEAD.\n    changed=subprocess.check_output([\"git\",\"diff\",\"--name-only\",BASE,\"HEAD\"],cwd=ROOT,text=True).splitlines()\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import historical_product_end\n        return historical_product_end()\n    return \"HEAD\"\n\ndef architecture():\n    scope()"
        ],
        [
            "[\"git\",\"diff\",\"--name-only\",BASE,\"HEAD\",\"--\",p]",
            "[\"git\",\"diff\",\"--name-only\",BASE,audited_product_end(),\"--\",p]"
        ]
    ],
    "qa/c06_08_query_audits.py": [
        [
            "def inventory():\n",
            "def audited_product_end():\n    # Preserve the prior implementation's no-product-change invariant.\n    # Exact successor scope is independently checked; runtime controls use HEAD.\n    changed=git(\"diff\",\"--name-only\",BASE,\"HEAD\").splitlines()\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import historical_product_end\n        return historical_product_end()\n    return \"HEAD\"\n\ndef inventory():\n"
        ],
        [
            "need(not git(\"diff\",\"--name-only\",BASE,\"HEAD\",\"--\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf\",\"frontend/\",\"backend/src/Crecisol.CredentialSecurity/\"),\"unapproved layer/source change\")",
            "need(not git(\"diff\",\"--name-only\",BASE,audited_product_end(),\"--\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf\",\"frontend/\",\"backend/src/Crecisol.CredentialSecurity/\"),\"unapproved layer/source change\")"
        ]
    ],
    "qa/c06_09_delivery_audits.py": [
        [
            "def inventory():\n",
            "def audited_product_end():\n    # Preserve the prior implementation's no-product-change invariant.\n    # Exact successor scope is independently checked; runtime controls use HEAD.\n    changed=git(\"diff\",\"--name-only\",BASE,\"HEAD\").splitlines()\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import historical_product_end\n        return historical_product_end()\n    return \"HEAD\"\n\ndef inventory():\n"
        ],
        [
            "need(not git(\"diff\",\"--name-only\",BASE,\"HEAD\",\"--\",\"frontend/\",\"database/migrations/\",\"database/operations/\",\"backend/src/Crecisol.CredentialSecurity/\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf\",\"docs/c06/C06_01_CATALOGO_ACCIONES.json\",\"docs/c06/C06_02_MATRIZ_ROLES_CAPACIDADES.json\"),\"unapproved source or persistence change\")",
            "need(not git(\"diff\",\"--name-only\",BASE,audited_product_end(),\"--\",\"frontend/\",\"database/migrations/\",\"database/operations/\",\"backend/src/Crecisol.CredentialSecurity/\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx\",\"docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.pdf\",\"docs/c06/C06_01_CATALOGO_ACCIONES.json\",\"docs/c06/C06_02_MATRIZ_ROLES_CAPACIDADES.json\"),\"unapproved source or persistence change\")"
        ],
        [
            "need(not git(\"diff\",\"--name-only\",BASE,\"HEAD\",\"--\",\"database/migrations/\",\"database/operations/\"),\"persistence privilege drift\")",
            "need(not git(\"diff\",\"--name-only\",BASE,audited_product_end(),\"--\",\"database/migrations/\",\"database/operations/\"),\"persistence privilege drift\")"
        ]
    ],
    "qa/c06_10_offensive_audits.py": [
        [
            "def scope():\n",
            "def audited_product_end():\n    # Preserve the prior implementation's no-product-change invariant.\n    # Exact successor scope is independently checked; runtime controls use HEAD.\n    changed=git(\"diff\",\"--name-only\",BASE,\"HEAD\").splitlines()\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import historical_product_end\n        return historical_product_end()\n    return \"HEAD\"\n\ndef scope():\n"
        ],
        [
            "need(not git(\"diff\",\"--name-only\",BASE,\"HEAD\",\"--\",path),\"unapproved product/authority change \"+path)",
            "need(not git(\"diff\",\"--name-only\",BASE,audited_product_end(),\"--\",path),\"unapproved product/authority change \"+path)"
        ]
    ],
    "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs": [
        [
            "        if (r.Operation == \"sessions/keepalive\")",
            "        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged.\n        if (r.Operation == \"delegation/catalog\")\n            return await C06DelegationCatalogPage(u, tenant, actor, account, member, session, factor, idle, r, ct);\n        if (r.Operation is \"delegation/inspect\" or \"delegation/prepare\" or \"delegation/confirm\")\n            return await C06DelegationTransition(u, tenant, actor, account, member, session, factor, idle, r, ct);\n        if (r.Operation == \"delegation/read\")\n            return await C06ReadDelegatedCase(u, tenant, actor, account, member, session, factor, idle, r);\n        if (r.Operation == \"sessions/keepalive\")"
        ],
        [
            "        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged.",
            "        if (r.Operation is \"privacy/requests/list\" or \"privacy/requests/prepare\" or \"privacy/requests/confirm\")\n            return await C06OwnPrivacyRequest(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged."
        ]
        ,
        [
            "        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged.",
            "        if (r.Operation is \"privacy/review/prepare\" or \"privacy/review/confirm\")\n            return await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged."
        ]
    ],
    "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs": [
        [
            "        public async Task<int> Run(string sql, params (string, object)[] parameters)",
            "        public Crecisol.Infrastructure.Authorization.MySqlC06DelegationLedger DelegationLedger() => new(db, tx);\n        public async Task<int> Run(string sql, params (string, object)[] parameters)"
        ]
        ,
        [
            "        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);",
            "        // Only the isolated review operations need serializable latest-version\n        // range locks; preserve the existing transaction level elsewhere.\n        var isolation=request.Operation is \"privacy/review/prepare\" or \"privacy/review/confirm\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;\n        await using var tx = await db.BeginTransactionAsync(isolation, ct);"
        ],
        [
            "        public Crecisol.Infrastructure.Authorization.MySqlC06DelegationLedger DelegationLedger() => new(db, tx);",
            "        public Crecisol.Infrastructure.Authorization.MySqlC06DelegationLedger DelegationLedger() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyReviewLedger PrivacyReviewLedger() => new(db, tx);"
        ]
    ],
    "qa/c06_03_context_audits.py": [
        [
            "    # Explicit sequential successor: preserve every other historical audit.",
            "    # Explicit sequential successor: preserve every other historical audit.\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact\n        require_exact(changed)\n        return changed"
        ]
    ],
    "qa/c06_04_abac_audits.py": [
        [
            "    # Explicit sequential successor: preserve every other historical audit.",
            "    # Explicit sequential successor: preserve every other historical audit.\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact\n        require_exact(changed)\n        return changed"
        ]
    ],
    "qa/c06_05_stepup_audits.py": [
        [
            "    # Explicit sequential successor: preserve every other historical audit.",
            "    # Explicit sequential successor: preserve every other historical audit.\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact\n        require_exact(changed)\n        return changed"
        ]
    ],
    "qa/c05_sha1_exclusive_audits.py": [
        [
            " ensure(bool(paths), \"empty current change scope\")",
            " ensure(bool(paths), \"empty current change scope\")\n if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in paths:\n  from c06_11_delegated_role_scope import require_exact\n  require_exact(paths)\n  return len(paths)"
        ]
    ],
    "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs": [
        [
            "                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n    }\n\n    private static async Task<IResult> Handle",
            "                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // C06-11 overlay: exact separate inventory, opt-in only.\n        if (C06DelegationHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06DelegationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey))\n            throw new InvalidOperationException(\"Delegation route inventory collision.\");\n        if (C06DelegationHttpContract.Enabled)\n            foreach (var operation in C06DelegationHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n    }\n\n    private static async Task<IResult> Handle"
        ],
        [
            "        var expectedFields = exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";",
            "        var delegated = C06DelegationHttpContract.TryFields(operation, out var delegatedFields);\n        var expectedFields = delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";\n        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();"
        ],
        [
            "                    if (name == \"code\" && !(operation == \"invitations/accept\" && value == \"enroll\")",
            "                    if (delegated && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();\n                    if (name == \"code\" && !(operation == \"invitations/accept\" && value == \"enroll\")"
        ],
        [
            "            if (!C06IdentityResponseProjection.TryApply(operation, result, out var safe))\n                return Results.Unauthorized();\n            if (browser) return browserTransport.Receipt(context, operation, safe, browserSession);\n            return safe.Allowed ? Results.Ok(safe.Value) : Results.Unauthorized();",
            "            if (!delegated)\n            {\n                if (!C06IdentityResponseProjection.TryApply(operation, result, out var safe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, safe, browserSession);\n                return safe.Allowed ? Results.Ok(safe.Value) : Results.Unauthorized();\n            }\n            if (!C06DelegationHttpContract.TryApply(operation, result, out var delegationSafe))\n                return Results.Unauthorized();\n            if (browser) return browserTransport.Receipt(context, operation, delegationSafe, browserSession);\n            return delegationSafe.Allowed ? Results.Ok(delegationSafe.Value) : Results.Unauthorized();"
        ],
        [
            "        // C06-11 overlay: exact separate inventory, opt-in only.",
            "        // Separate self-service privacy intake overlay. No delegation or\n        // platform claim can authorize a request about another subject.\n        if (C06PrivacyRequestHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyRequestHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyRequestHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy request route inventory collision.\");\n        if (C06PrivacyRequestHttpContract.Enabled)\n            foreach (var operation in C06PrivacyRequestHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // C06-11 overlay: exact separate inventory, opt-in only."
        ],
        [
            "        var expectedFields = delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];",
            "        var privacy = C06PrivacyRequestHttpContract.TryFields(operation, out var privacyFields);\n        var expectedFields = privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"
        ],
        [
            "        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();",
            "        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();\n        if (privacy && !C06PrivacyRequestHttpContract.Enabled) return Results.NotFound();"
        ],
        [
            "                    if (delegated && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))",
            "                    if ((delegated || privacy) && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))"
        ],
        [
            "            if (!delegated)\n            {",
            "            if (privacy)\n            {\n                if (!C06PrivacyRequestHttpContract.TryApply(operation, result, out var privacySafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, privacySafe, browserSession);\n                return privacySafe.Allowed ? Results.Ok(privacySafe.Value) : Results.Unauthorized();\n            }\n            if (!delegated)\n            {"
        ]
    ],
    "qa/c06_01_permissions_catalog_audit.py": [
        [
            "def verify_catalog(data, source, program):\n",
            "def verify_delegation_overlay(source):\n    \"\"\"C06-11 is an explicit isolated successor, never a normative grant.\"\"\"\n    path=ROOT/\"docs/c06/C06_11_CATALOGO_DELEGACION_V3.json\"\n    marker=\"foreach (var operation in C06DelegationHttpContract.Operations)\"\n    contract_path=ROOT/\"backend/src/Crecisol.Api/Contracts/C06DelegationHttpContract.cs\"\n    if marker not in source:\n        need(not path.exists() and not contract_path.exists(),\"delegation overlay without route registration\")\n        return\n    need(source.count(marker)==1 and path.is_file() and contract_path.is_file(),\"delegation overlay missing\")\n    contract=contract_path.read_text(encoding=\"utf-8\")\n    pairs=re.findall(r'\\[\"([^\"]+)\"\\]\\s*=\\s*\\[([^\\]]*)\\]',contract)\n    actual={name:re.findall(r'\"([^\"]+)\"',fields) for name,fields in pairs}\n    expected={\"delegation/prepare\":[\"command\",\"branchId\",\"resourceId\",\"membershipId\",\"roleId\",\"roleRevision\",\"membershipRevision\",\"ceilingRevision\",\"grantRevision\",\"expiresAtUtc\",\"reason\"],\"delegation/confirm\":[\"command\",\"branchId\",\"resourceId\",\"membershipId\",\"roleId\",\"roleRevision\",\"membershipRevision\",\"ceilingRevision\",\"grantRevision\",\"expiresAtUtc\",\"reason\",\"challenge\",\"code\"],\"delegation/read\":[\"branchId\",\"resourceId\"],\"delegation/inspect\":[\"branchId\",\"resourceId\",\"membershipId\",\"roleId\"],\"delegation/catalog\":[\"cursor\"]}\n    responses={\"delegation/prepare\":[\"challenge\",\"expiresAtUtc\"],\"delegation/confirm\":[\"accepted\"],\"delegation/read\":[\"reference\"],\"delegation/inspect\":[\"roleCode\",\"roleRevision\",\"membershipRevision\",\"ceilingRevision\",\"grantRevision\",\"canAssign\",\"canRevoke\",\"maxExpiresAtUtc\"],\"delegation/catalog\":[\"items\",\"nextCursor\"]}\n    boundaries={\"delegation/prepare\":\"tenant_administrator_exact_scope\",\"delegation/confirm\":\"tenant_administrator_exact_scope_fresh_mfa\",\"delegation/read\":\"tenant_recipient_exact_resource_live_provenance\",\"delegation/inspect\":\"tenant_administrator_exact_candidate_advisory\",\"delegation/catalog\":\"tenant_administrator_bounded_live_candidate_catalog\"}\n    need(len(pairs)==5 and actual==expected,\"delegation request inventory drift\")\n    data=json.loads(path.read_text(encoding=\"utf-8\"))\n    previous=ROOT/\"docs/c06/C06_11_CATALOGO_DELEGACION_V2.json\"\n    need(previous.is_file(),\"historical delegation overlay missing\")\n    prior=json.loads(previous.read_text(encoding=\"utf-8\"))\n    need(prior[\"schema_version\"]==2 and prior[\"actions\"]==data[\"actions\"][:4],\n         \"historical delegation contracts changed\")\n    need(data[\"schema_version\"]==3 and data[\"previous_overlay\"]==\"docs/c06/C06_11_CATALOGO_DELEGACION_V2.json\" and\n         data[\"authority\"]==\"DOCUMENTATION_ONLY_NOT_RUNTIME_AUTHORIZATION\" and\n         data[\"base_operational_contracts\"]==79 and data[\"activated_normative\"]==[] and\n         data[\"feature_gate\"]==\"CRECISOL_C06_DELEGATION_LAB_ENABLED=true_and_C05_LOCAL_IDENTITY_ENABLED=true_and_local_isolation\",\n         \"delegation feature gate or premature normative activation\")\n    seen=set()\n    for row in data[\"actions\"]:\n        op=row[\"operation_code\"]\n        need(op in expected and op not in seen and row[\"required_fields\"]==expected[op] and\n             row[\"response_fields\"]==responses[op] and row[\"boundary\"]==boundaries[op] and\n             row[\"action_id\"]==\"identity.\"+op.replace(\"/\",\".\") and row[\"http_method\"]==\"POST\" and\n             row[\"http_route\"]==\"/api/v1/identity/\"+op and row[\"source_file\"]==SOURCE and row[\"realm\"]==\"tenant\" and\n             row[\"authorization_from\"]==\"backend_only\" and row[\"general_role_grantable\"] is False and\n             row[\"ui_grant_source\"] is False and row[\"registered_in_local_api\"] is True and\n             row[\"denied_payload\"]==\"empty\" and row[\"cache_control\"]==\"no-store, private\",\n             \"delegation route/response boundary drift\")\n        seen.add(op)\n    need(seen==set(expected),\"delegation routes missing\")\n    need(data[\"negative_scenarios\"]==[\"anonymous\",\"forged_bearer\",\"wrong_host\",\"injected_tenant\",\"extra_field\",\"duplicate_field\",\"wrong_origin\",\"browser_without_csrf\"],\"delegation negative matrix drift\")\n    for token in ('if (C06DelegationHttpContract.Enabled)',marker,'endpoints.MapPost(\"/api/v1/identity/\" + selected,',\n                  'if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();',\n                  'C06DelegationHttpContract.TryApply(operation, result, out var delegationSafe)',\n                  'browserTransport.Receipt(context, operation, delegationSafe, browserSession)'):\n        need(token in source,\"delegation transport gate missing \"+token)\n    need(source.index(\"C06DelegationHttpContract.TryApply(operation, result, out var delegationSafe)\")<\n         source.index(\"Results.Ok(delegationSafe.Value)\"),\"delegation raw response bypass\")\n    need('Environment.GetEnvironmentVariable(\"CRECISOL_C06_DELEGATION_LAB_ENABLED\") == \"true\"' in contract and\n         \"if(!result.Allowed) return true\" in contract and \"C06IdentityResponseProjection.TryApply(\" in contract and\n         \"JsonSerializer.Serialize\" not in contract and \"inspection.CanAssign==inspection.CanRevoke\" in contract and\n         \"inspection.GrantRevision.ToString(CultureInfo.InvariantCulture)\" in contract and\n         \"catalog.Items.Count>8\" in contract and 'TryApply(\"delegation/inspect\",result with {Value=item.Inspection}' in contract,\"delegation projection/privacy drift\")\n\ndef verify_catalog(data, source, program):\n"
        ],
        [
            "    verify_exception_overlay(source)\n    rows = data.get(\"api_actions\")",
            "    verify_exception_overlay(source)\n    verify_delegation_overlay(source)\n    rows = data.get(\"api_actions\")"
        ],
        [
            "def verify_catalog(data, source, program):\n",
            "def verify_privacy_requests_overlay(source):\n    path=ROOT/\"docs/c06/C06_11_CATALOGO_PRIVACIDAD_V1.json\"\n    contract_path=ROOT/\"backend/src/Crecisol.Api/Contracts/C06PrivacyRequestHttpContract.cs\"\n    marker=\"foreach (var operation in C06PrivacyRequestHttpContract.Operations)\"\n    if marker not in source:\n        need(not path.exists() and not contract_path.exists(),\"unregistered privacy overlay\")\n        return\n    need(source.count(marker)==1 and path.is_file() and contract_path.is_file(),\"privacy overlay missing\")\n    data=json.loads(path.read_text(encoding=\"utf-8\"))\n    contract=contract_path.read_text(encoding=\"utf-8\")\n    pairs=re.findall(r'\\[\"([^\"]+)\"\\]\\s*=\\s*\\[([^\\]]*)\\]',contract)\n    expected={\"privacy/requests/list\":[\"cursor\"],\"privacy/requests/prepare\":[\"requestKey\",\"right\",\"category\",\"reason\"],\"privacy/requests/confirm\":[\"requestKey\",\"right\",\"category\",\"reason\",\"challenge\",\"code\"]}\n    responses={\"privacy/requests/list\":[\"items\",\"nextCursor\"],\"privacy/requests/prepare\":[\"challenge\",\"expiresAtUtc\"],\"privacy/requests/confirm\":[\"requestId\",\"right\",\"category\",\"submittedAtUtc\",\"status\",\"assessment\"]}\n    boundaries={\"privacy/requests/list\":\"own_subject_tenant_metadata_only\",\"privacy/requests/prepare\":\"own_subject_exact_request_preparation\",\"privacy/requests/confirm\":\"own_subject_fresh_mfa_idempotent_receipt\"}\n    need(len(pairs)==3 and {name:re.findall(r'\"([^\"]+)\"',fields) for name,fields in pairs}==expected,\n         \"privacy request fields drift\")\n    need(data[\"schema_version\"]==1 and data[\"authority\"]==\"DOCUMENTATION_ONLY_NOT_RUNTIME_AUTHORIZATION\" and\n         data[\"scope\"]==\"laboratory_self_service_intake_only\" and data[\"activated_normative\"]==[] and\n         data[\"feature_gate\"]==\"CRECISOL_C06_PRIVACY_REQUESTS_LAB_ENABLED=true_and_C05_LOCAL_IDENTITY_ENABLED=true_and_local_isolation\",\n         \"privacy intake gate or premature activation\")\n    seen=set()\n    for row in data[\"actions\"]:\n        op=row[\"operation_code\"]\n        need(op in expected and op not in seen and row[\"required_fields\"]==expected[op] and\n             row[\"response_fields\"]==responses[op] and row[\"boundary\"]==boundaries[op] and\n             row[\"http_route\"]==\"/api/v1/identity/\"+op and row[\"http_method\"]==\"POST\" and row[\"source_file\"]==SOURCE and\n             row[\"realm\"]==\"tenant\" and row[\"authorization_from\"]==\"backend_only\" and row[\"denied_payload\"]==\"empty\" and\n             row[\"cache_control\"]==\"no-store, private\",\"privacy request contract drift\")\n        seen.add(op)\n    need(seen==set(expected),\"privacy operations missing\")\n    need(data[\"rights\"]==[\"access\",\"rectify\",\"erase\",\"object\"] and data[\"categories\"]==[\"profile\",\"identity\",\"security\",\"case-records\"],\n         \"privacy closed vocabulary drift\")\n    need(data[\"assessment\"]=={\"identity\":\"mfa-verified\",\"purpose\":\"pending\",\"legalBasis\":\"pending\",\"retention\":\"pending\",\"legalHold\":\"pending\",\"disposition\":\"pending\"},\"privacy assessment fabricated\")\n    for token in ('if (C06PrivacyRequestHttpContract.Enabled)',marker,\n                  'if (privacy && !C06PrivacyRequestHttpContract.Enabled) return Results.NotFound();',\n                  'C06PrivacyRequestHttpContract.TryApply(operation, result, out var privacySafe)',\n                  'browserTransport.Receipt(context, operation, privacySafe, browserSession)'):\n        need(token in source,\"privacy transport gate missing \"+token)\n    need(\"if(!result.Allowed)return true\" in contract and \"legalHold=\\\"pending\\\"\" in contract and\n         \"JsonSerializer.Serialize\" not in contract,\"privacy response not closed\")\n\ndef verify_catalog(data, source, program):\n"
        ],
        [
            "    verify_delegation_overlay(source)\n    rows = data.get(\"api_actions\")",
            "    verify_delegation_overlay(source)\n    verify_privacy_requests_overlay(source)\n    rows = data.get(\"api_actions\")"
        ]
    ],
    "qa/c06_06_exceptional_scope.py": [
        [
            "def require_exact(changed):\n",
            "def require_exact(changed):\n    if \"docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md\" in changed:\n        from c06_11_delegated_role_scope import require_exact\n        return require_exact(changed)\n"
        ]
    ],
    "frontend/src/app/identity/identity-api.service.ts": [
        [
            "import { canonicalPhotoPixels } from './canonical-photo-pixels';",
            "import { canonicalPhotoPixels } from './canonical-photo-pixels';\nimport { decodeDelegationPage, decodeInspection, decodeDelegationChallenge, decodeDelegationAccepted,\n  exactSelection, type DelegationSelection, type DelegationIntent, type DelegationPage,\n  type DelegationInspection, type DelegationChallenge } from './delegation-client.model';"
        ],
        [
            "  private sessionRevision = 0;",
            "  private sessionRevision = 0;\n  private readonly delegationContextValue = signal(0);\n  readonly delegationContext = this.delegationContextValue.asReadonly();"
        ],
        [
            "        this.stateValue.set('authenticated');",
            "        this.delegationContextValue.update(v => v + 1);\n        this.stateValue.set('authenticated');"
        ],
        [
            "    this.enrollmentRequired.set(false);\n    this.stateValue.set('authenticated');",
            "    this.enrollmentRequired.set(false);\n    this.delegationContextValue.update(v => v + 1);\n    this.stateValue.set('authenticated');"
        ],
        [
            "  async readPrivate(branchId: string, resourceId: string): Promise<void> {",
            "  // Only the four closed operations are callable by this editor. Check\n  // both C05 session revision and context epoch before accepting a response.\n  private async delegationPost(operation: 'catalog'|'inspect'|'prepare'|'confirm', body: object): Promise<unknown> {\n    const revision=this.sessionRevision, context=this.delegationContext();\n    if(this.state()!=='authenticated') throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('delegation/'+operation,body);\n    if(revision!==this.sessionRevision || context!==this.delegationContext() ||\n        this.state()!=='authenticated') throw new Error('identity_unavailable');\n    return response;\n  }\n  async delegationCatalog(cursor: string): Promise<DelegationPage> {\n    return decodeDelegationPage(await this.delegationPost('catalog',{cursor}));\n  }\n  async delegationInspect(selection: DelegationSelection): Promise<DelegationInspection> {\n    return decodeInspection(await this.delegationPost('inspect',exactSelection(selection)));\n  }\n  async delegationPrepare(intent: DelegationIntent): Promise<DelegationChallenge> {\n    return decodeDelegationChallenge(await this.delegationPost('prepare',intent));\n  }\n  async delegationConfirm(intent: DelegationIntent, challenge: string, code: string): Promise<void> {\n    decodeDelegationAccepted(await this.delegationPost('confirm',{...intent,challenge,code}));\n  }\n\n  async readPrivate(branchId: string, resourceId: string): Promise<void> {"
        ],
        [
            "    ++this.sessionRevision;\n    ++this.pendingRequestRevision;",
            "    ++this.sessionRevision;\n    this.delegationContextValue.update(v => v + 1);\n    ++this.pendingRequestRevision;"
        ],
        [
            "import { createTotpQr } from './totp-setup-qr';",
            "import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';\nimport { createTotpQr } from './totp-setup-qr';"
        ],
        [
            "  async readPrivate(branchId: string, resourceId: string): Promise<void> {",
            "  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/requests/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async privacyRequests(cursor:string):Promise<PrivacyPage>{\n    return decodePrivacyPage(await this.privacyPost('list',{cursor}));\n  }\n  async privacyPrepare(intent:PrivacyIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyPost('prepare',intent));\n  }\n  async privacyConfirm(intent:PrivacyIntent,challenge:string,code:string):Promise<PrivacyReceipt>{\n    return decodePrivacyReceipt(await this.privacyPost('confirm',{...intent,challenge,code}));\n  }\n\n  async readPrivate(branchId: string, resourceId: string): Promise<void> {"
        ]
    ],
    "frontend/src/app/pages/identity-flow-views.component.ts": [
        [
            "import { IdentityApiService } from '../identity/identity-api.service';",
            "import { IdentityApiService } from '../identity/identity-api.service';\nimport { DelegationEditorComponent } from './delegation-editor.component';"
        ],
        [
            "  imports: [InstitutionalModalComponent, InstitutionalCardComponent, InstitutionalStateComponent, SecureFieldFeedbackDirective],",
            "  imports: [InstitutionalModalComponent, InstitutionalCardComponent, InstitutionalStateComponent, SecureFieldFeedbackDirective, DelegationEditorComponent],"
        ],
        [
            "import { DelegationEditorComponent } from './delegation-editor.component';",
            "import { DelegationEditorComponent } from './delegation-editor.component';\nimport { PrivacyRequestsComponent } from './privacy-requests.component';"
        ],
        [
            "SecureFieldFeedbackDirective, DelegationEditorComponent],",
            "SecureFieldFeedbackDirective, DelegationEditorComponent, PrivacyRequestsComponent],"
        ]
    ],
    "frontend/src/app/pages/identity-workspace.component.html": [
        [
            "  <!-- Permission details remain keyboard-accessible after the task-first queue. -->",
            "  <cs-delegation-editor />\n  <!-- Permission details remain keyboard-accessible after the task-first queue. -->"
        ],
        [
            "} @else if (view() === 'historial') {",
            "  <cs-privacy-requests />\n} @else if (view() === 'historial') {"
        ]
    ]
}
# Exact successor changes against the previously tested 030 tree.
REVIEW_HISTORICAL_EDITS={
    "backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs": [
        [
            "            }\n        // Separate self-service privacy intake overlay. No delegation or",
            "            }\n        // Review is independent of intake, delegation and platform roles.\n        if (C06PrivacyReviewHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyReviewHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyReviewHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyReviewHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy review route inventory collision.\");\n        if (C06PrivacyReviewHttpContract.Enabled)\n            foreach (var operation in C06PrivacyReviewHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // Separate self-service privacy intake overlay. No delegation or"
        ],
        [
            "        var privacy = C06PrivacyRequestHttpContract.TryFields(operation, out var privacyFields);\n        var expectedFields = privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";\n        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();\n        if (privacy && !C06PrivacyRequestHttpContract.Enabled) return Results.NotFound();\n        var browser = OperationalBrowserSessionTransport.IsBrowser(request);",
            "        var privacy = C06PrivacyRequestHttpContract.TryFields(operation, out var privacyFields);\n        var review = C06PrivacyReviewHttpContract.TryFields(operation, out var reviewFields);\n        var expectedFields = review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";\n        if (delegated && !C06DelegationHttpContract.Enabled) return Results.NotFound();\n        if (privacy && !C06PrivacyRequestHttpContract.Enabled) return Results.NotFound();\n        if (review && !C06PrivacyReviewHttpContract.Enabled) return Results.NotFound();\n        var browser = OperationalBrowserSessionTransport.IsBrowser(request);"
        ],
        [
            "                    if ((name is \"challenge\" or \"token\") && (value.Length != 64 || !value.All(Uri.IsHexDigit))) return Results.BadRequest();\n                    if ((delegated || privacy) && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))",
            "                    if ((name is \"challenge\" or \"token\") && (value.Length != 64 || !value.All(Uri.IsHexDigit))) return Results.BadRequest();\n                    if (review && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();\n                    if ((delegated || privacy) && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))"
        ],
        [
            "                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > 10 || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }",
            "                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > (review && name == \"expectedRevision\" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }"
        ],
        [
            "            if (operation == \"platform/incidents/report\") return Results.Accepted(value: new { accepted = true });\n            if (privacy)",
            "            if (operation == \"platform/incidents/report\") return Results.Accepted(value: new { accepted = true });\n            if (review)\n            {\n                if (!C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, reviewSafe, browserSession);\n                return reviewSafe.Allowed ? Results.Ok(reviewSafe.Value) : Results.Unauthorized();\n            }\n            if (privacy)"
        ]
    ],
    "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs": [
        [
            "            return await C06OwnPrivacyRequest(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        if (r.Operation is \"privacy/review/prepare\" or \"privacy/review/confirm\")\n            return await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);",
            "            return await C06OwnPrivacyRequest(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        if (r.Operation is \"privacy/review/catalog\" or \"privacy/review/inspect\" or \"privacy/review/prepare\" or \"privacy/review/confirm\")\n            return await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);"
        ]
    ],
    "backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs": [
        [
            "        // range locks; preserve the existing transaction level elsewhere.\n        var isolation=request.Operation is \"privacy/review/prepare\" or \"privacy/review/confirm\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;",
            "        // range locks; preserve the existing transaction level elsewhere.\n        var isolation=request.Operation is \"privacy/review/catalog\" or \"privacy/review/inspect\" or \"privacy/review/prepare\" or \"privacy/review/confirm\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;"
        ]
    ],
    "qa/c06_01_permissions_catalog_audit.py": [
        [
            "\ndef verify_catalog(data, source, program):",
            "\ndef verify_privacy_review_overlay(source):\n    path=ROOT/\"docs/c06/C06_11_CATALOGO_REVISION_PRIVACIDAD_V1.json\"\n    contract_path=ROOT/\"backend/src/Crecisol.Api/Contracts/C06PrivacyReviewHttpContract.cs\"\n    marker=\"foreach (var operation in C06PrivacyReviewHttpContract.Operations)\"\n    if marker not in source:\n        need(not path.exists() and not contract_path.exists(),\"unregistered review overlay\")\n        return\n    need(source.count(marker)==1 and path.is_file() and contract_path.is_file(),\"review overlay missing\")\n    data=json.loads(path.read_text(encoding=\"utf-8\"))\n    contract=contract_path.read_text(encoding=\"utf-8\")\n    prefix=\"privacy/review/\"\n    selection=[\"requestId\",\"command\",\"expectedRevision\",\"policyRevision\",\"basisRevision\",\"authorityRevision\",\"outcome\"]\n    expected={prefix+\"catalog\":[\"cursor\"],prefix+\"inspect\":[\"requestId\"],\n              prefix+\"prepare\":selection,prefix+\"confirm\":selection+[\"challenge\",\"code\"]}\n    responses={prefix+\"catalog\":[\"items\",\"nextCursor\"],\n               prefix+\"inspect\":[\"requestId\",\"right\",\"category\",\"submittedAtUtc\",\"command\",\"expectedRevision\",\n                                  \"policyRevision\",\"basisRevision\",\"authorityRevision\",\"outcome\"],\n               prefix+\"prepare\":[\"challenge\",\"expiresAtUtc\"],\n               prefix+\"confirm\":[\"requestId\",\"eventId\",\"revision\",\"outcome\",\"status\",\"disposition\"]}\n    boundaries={prefix+\"catalog\":\"live_assigned_review_candidates_only\",\n                prefix+\"inspect\":\"exact_assigned_request_current_eligible_operation\",\n                prefix+\"prepare\":\"exact_assigned_review_intent_no_evaluation\",\n                prefix+\"confirm\":\"fresh_mfa_exact_review_event_not_disposition\"}\n    pairs=re.findall(r'\\[\"([^\"]+)\"\\]\\s*=\\s*\\[([^\\]]*)\\]',contract)\n    need(len(pairs)==4 and {name:re.findall(r'\"([^\"]+)\"',fields) for name,fields in pairs}==expected,\n         \"review request fields drift\")\n    need(data[\"schema_version\"]==1 and data[\"authority\"]==\"DOCUMENTATION_ONLY_NOT_RUNTIME_AUTHORIZATION\" and\n         data[\"scope\"]==\"laboratory_assigned_privacy_review_only\" and data[\"activated_normative\"]==[] and\n         data[\"page_size\"]==3 and data[\"commands\"]==[\"assess\",\"attest\"] and\n         data[\"outcomes\"]==[\"needs-evidence\",\"deferred\",\"not-applicable\",\"further-review\"] and\n         data[\"feature_gate\"]==\"CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED=true_and_C05_LOCAL_IDENTITY_ENABLED=true_and_local_isolation\",\n         \"review gate or premature normative activation\")\n    seen=set()\n    for row in data[\"actions\"]:\n        op=row[\"operation_code\"]\n        need(op in expected and op not in seen and row[\"required_fields\"]==expected[op] and\n             row[\"response_fields\"]==responses[op] and row[\"boundary\"]==boundaries[op] and\n             row[\"http_route\"]==\"/api/v1/identity/\"+op and row[\"http_method\"]==\"POST\" and row[\"source_file\"]==SOURCE and\n             row[\"action_id\"]==\"identity.\"+op.replace(\"/\",\".\") and row[\"realm\"]==\"tenant\" and\n             row[\"authorization_from\"]==\"backend_only\" and row[\"denied_payload\"]==\"empty\" and\n             row[\"cache_control\"]==\"no-store, private\",\"review contract drift\")\n        seen.add(op)\n    need(seen==set(expected),\"review operations missing\")\n    for token in (\"if (C06PrivacyReviewHttpContract.Enabled)\",marker,\n                  \"if (review && !C06PrivacyReviewHttpContract.Enabled) return Results.NotFound();\",\n                  \"C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe)\",\n                  \"browserTransport.Receipt(context, operation, reviewSafe, browserSession)\",\n                  'if (review && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))'):\n        need(token in source,\"review transport gate missing \"+token)\n    for token in (\"if(!result.Allowed)return true\",\"page.Items.Count>3\",\"Revision(r.ExpectedRevision)\",\n                  'status=\"evaluation-recorded\",disposition=\"pending\"',\"ValidCursor(page.NextCursor)\"):\n        need(token in contract,\"review closed projection missing \"+token)\n    need(\"JsonSerializer.Serialize\" not in contract and \"AuthorityEvidenceId\" not in contract and\n         \"ReviewerMembershipId\" not in contract,\"review response discloses internal evidence\")\n\n\ndef verify_catalog(data, source, program):"
        ],
        [
            "    verify_privacy_requests_overlay(source)\n    rows = data.get(\"api_actions\")",
            "    verify_privacy_requests_overlay(source)\n    verify_privacy_review_overlay(source)\n    rows = data.get(\"api_actions\")"
        ]
    ]
}
for _path,_pairs in REVIEW_HISTORICAL_EDITS.items():
    HISTORICAL_EDITS[_path].extend(_pairs)
# Exact UI successor changes against the preceding review HTTP tree.
REVIEW_UI_HISTORICAL_EDITS={
    "frontend/src/app/identity/identity-api.service.ts": [
        [
            "import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';",
            "import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';\nimport { decodeReviewPage, decodeReviewCandidate, decodeReviewReceipt, type ReviewIntent, type ReviewCandidate,\n  type ReviewPage, type ReviewReceipt } from './privacy-review-client.model';"
        ],
        [
            "  async readPrivate(branchId: string, resourceId: string): Promise<void> {",
            "  private async privacyReviewPost(operation:'catalog'|'inspect'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/review/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async privacyReviewCatalog(cursor:string):Promise<ReviewPage>{\n    return decodeReviewPage(await this.privacyReviewPost('catalog',{cursor}));\n  }\n  async privacyReviewInspect(requestId:string):Promise<ReviewCandidate>{\n    return decodeReviewCandidate(await this.privacyReviewPost('inspect',{requestId}));\n  }\n  async privacyReviewPrepare(intent:ReviewIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyReviewPost('prepare',intent));\n  }\n  async privacyReviewConfirm(intent:ReviewIntent,challenge:string,code:string):Promise<ReviewReceipt>{\n    return decodeReviewReceipt(await this.privacyReviewPost('confirm',{...intent,challenge,code}),intent);\n  }\n\n  async readPrivate(branchId: string, resourceId: string): Promise<void> {"
        ]
    ],
    "frontend/src/app/pages/identity-flow-views.component.ts": [
        [
            "import { PrivacyRequestsComponent } from './privacy-requests.component';",
            "import { PrivacyRequestsComponent } from './privacy-requests.component';\nimport { PrivacyReviewComponent } from './privacy-review.component';"
        ],
        [
            "DelegationEditorComponent, PrivacyRequestsComponent],",
            "DelegationEditorComponent, PrivacyRequestsComponent, PrivacyReviewComponent],"
        ]
    ],
    "frontend/src/app/pages/identity-workspace.component.html": [
        [
            "  <cs-delegation-editor />",
            "  <cs-delegation-editor />\n  <cs-privacy-review />"
        ]
    ]
}
for _path,_pairs in REVIEW_UI_HISTORICAL_EDITS.items():
    HISTORICAL_EDITS[_path].extend(_pairs)
# Exact historical test-only hardening: no change to ABAC policy or SQL migration.
HISTORICAL_EDITS["database/tests/c06_04_abac_mysql.sh"]=[
    [
        "ready=0\nfor _ in $(seq 1 120); do\n  if docker exec -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" mysql -uroot -Nse 'SELECT 1' >/dev/null 2>&1; then\n    ready=1; break\n  fi\n  sleep 1\ndone\n[[ \"$ready\" == 1 ]] || { docker logs \"$NAME\"; exit 1; }\nsql() {\n  docker exec -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" \\\n    mysql -uroot -N -B -D crecisol_c05 -e \"$1\"\n}\napply() {\n  docker exec -i -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" mysql -uroot crecisol_c05 < \"$1\"\n}\n",
        "ready=0\nfor _ in $(seq 1 120); do\n  # The official image initializes using a temporary socket-only server.\n  # Do not accept that server as ready; wait for authenticated TCP and schema.\n  if docker exec -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" mysql --protocol=TCP -h127.0.0.1 -uroot -D crecisol_c05 -Nse \"SELECT VERSION() LIKE '8.4.%'\" 2>/dev/null | grep -qx 1; then\n    ready=1; break\n  fi\n  sleep 1\ndone\n[[ \"$ready\" == 1 ]] || { docker logs \"$NAME\"; exit 1; }\nsql() {\n  docker exec -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" \\\n    mysql --protocol=TCP -h127.0.0.1 -uroot -N -B -D crecisol_c05 -e \"$1\"\n}\napply() {\n  docker exec -i -e \"MYSQL_PWD=$PASSWORD\" \"$NAME\" mysql --protocol=TCP -h127.0.0.1 -uroot crecisol_c05 < \"$1\"\n}\n"
    ],
    [
        "rejected=0\nreject() {\n  if sql \"$1\" >/dev/null 2>&1; then\n    echo \"FAIL C06-04 unexpectedly permitted: $2\" >&2; exit 1\n  fi\n  rejected=$((rejected+1))\n  echo \"PASS C06-04 rejected $2\"\n}\n",
        "rejected=0\nreject() {\n  local error code cause matched=0\n  local -a causes\n  if error=\"$(sql \"$1\" 2>&1)\"; then\n    echo \"FAIL C06-04 unexpectedly permitted: $2\" >&2; exit 1\n  fi\n  # A stopped server, malformed query, or missing table is not a denial.\n  code=\"$(printf '%s\\n' \"$error\" | sed -nE 's/^ERROR ([0-9]+) .*/\\1/p')\"\n  # Only explicitly listed constraints can qualify; no generic CHECK pass.\n  IFS='|' read -r -a causes <<< \"$4\"\n  for cause in \"${causes[@]}\"; do\n    if [[ -n \"$cause\" && \"$error\" == *\"$cause\"* ]]; then matched=1; fi\n  done\n  if [[ \"$code\" != \"$3\" || \"$matched\" != 1 ]]; then\n    printf 'FAIL C06-04 wrong SQL rejection: %s (expected %s/%s; actual %s)\\n' \"$2\" \"$3\" \"$4\" \"${code:-none}\" >&2\n    exit 1\n  fi\n  rejected=$((rejected+1))\n  echo \"PASS C06-04 rejected $2 (MySQL $3)\"\n}\n"
    ],
    [
        "# Each of these must be rejected by MySQL 8.4 using real FK/CHECK/UNIQUE/triggers.\n# A new assignment id is used so a duplicate key cannot mask the intended cause.\nA=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA')\"\nB=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB')\"\nMEMBER=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA11')\"\nOWNER=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA12')\"\nB_MEMBER=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB11')\"\nBRANCH=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA21')\"\nOTHER_BRANCH=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA22')\"\nRESOURCE=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA31')\"\nOTHER_RESOURCE=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA32')\"\nB_BRANCH=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB21')\"\nB_RESOURCE=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB31')\"\nSEED=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA61')\"\ninsert=\"INSERT INTO c06_case_resource_assignment(tenant_id,assignment_id,branch_id,resource_id,account_id,approved_by_account_id,action_id,assignment_state,revision,issued_at_utc,expires_at_utc)\"\nwindow=\"1,1,UTC_TIMESTAMP(6)-INTERVAL 1 HOUR,UTC_TIMESTAMP(6)+INTERVAL 1 DAY\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$B_MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign company account cannot be assigned into tenant A\"\nreject \"$insert VALUES($A,$SEED,$B_BRANCH,$B_RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign company branch/resource cannot be assigned into tenant A\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$B_MEMBER,'identity.private.read',$window)\" \"foreign company approver cannot mint tenant A assignment\"\nreject \"$insert VALUES($A,$SEED,$OTHER_BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"branch spoofing with same-company case fails FK\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$B_RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign resource fails resource FK\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'cases.write',$window)\" \"unregistered action cannot be granted\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'*',$window)\" \"wildcard action never granted\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',0,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"invalid assignment state\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"zero revision rejected\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)-INTERVAL 1 DAY)\" \"negative validity window rejected\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 45 DAY)\" \"overlong validity window rejected\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',3,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"revoked state without revoked timestamp rejected\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"duplicate tenant/branch/resource/actor/action rejected\"\nreject \"UPDATE c06_case_resource_assignment SET tenant_id=$B,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"cross-tenant reparenting rejected\"\nreject \"UPDATE c06_case_resource_assignment SET branch_id=$OTHER_BRANCH,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"cross-branch reparenting rejected\"\nreject \"UPDATE c06_case_resource_assignment SET resource_id=$OTHER_RESOURCE,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"same-branch cross-resource reparenting rejected\"\nreject \"UPDATE c06_case_resource_assignment SET account_id=$OWNER,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"assignment cannot silently transfer to coworker\"\nreject \"UPDATE c06_case_resource_assignment SET action_id='cases.write',revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"action change rejected\"\nreject \"UPDATE c06_case_resource_assignment SET revision=0 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revision rollback rejected\"\nreject \"DELETE FROM c06_case_resource_assignment WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"assignment cannot be deleted instead of revoked\"\n\n",
        "# Each of these must be rejected by MySQL 8.4 using real FK/CHECK/UNIQUE/triggers.\n# Use a new assignment ID AND an unused scope for checks that must not hit\n# the existing actor/action unique key. The duplicate case retains that scope.\nA=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA')\"\nB=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB')\"\nMEMBER=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA11')\"\nOWNER=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA12')\"\nB_MEMBER=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB11')\"\nBRANCH=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA21')\"\nOTHER_BRANCH=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA22')\"\nRESOURCE=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA31')\"\nOTHER_RESOURCE=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA32')\"\nB_BRANCH=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB21')\"\nB_RESOURCE=\"UNHEX('BBBBBBBBBBBBBBBBBBBBBBBBBBBBBB31')\"\nSEED=\"UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA61')\"\ninsert=\"INSERT INTO c06_case_resource_assignment(tenant_id,assignment_id,branch_id,resource_id,account_id,approved_by_account_id,action_id,assignment_state,revision,issued_at_utc,expires_at_utc)\"\nwindow=\"1,1,UTC_TIMESTAMP(6)-INTERVAL 1 HOUR,UTC_TIMESTAMP(6)+INTERVAL 1 DAY\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$B_MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign company account cannot be assigned into tenant A\" 1452 \"fk_c06_case_member\"\nreject \"$insert VALUES($A,$SEED,$B_BRANCH,$B_RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign company branch/resource cannot be assigned into tenant A\" 1452 \"fk_c06_case_resource\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$B_MEMBER,'identity.private.read',$window)\" \"foreign company approver cannot mint tenant A assignment\" 1452 \"fk_c06_case_approver\"\nreject \"$insert VALUES($A,$SEED,$OTHER_BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"branch spoofing with same-company case fails FK\" 1452 \"fk_c06_case_resource\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$B_RESOURCE,$MEMBER,$OWNER,'identity.private.read',$window)\" \"foreign resource fails resource FK\" 1452 \"fk_c06_case_resource\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'cases.write',$window)\" \"unregistered action cannot be granted\" 3819 \"ck_c06_case_action_exact\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'*',$window)\" \"wildcard action never granted\" 3819 \"ck_c06_case_action_exact\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$OWNER,'identity.private.read',0,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"invalid assignment state\" 3819 \"ck_c06_case_state|ck_c06_case_revocation\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"zero revision rejected\" 3819 \"ck_c06_case_revision\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)-INTERVAL 1 DAY)\" \"negative validity window rejected\" 3819 \"ck_c06_case_time\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 45 DAY)\" \"overlong validity window rejected\" 3819 \"ck_c06_case_time\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$OTHER_RESOURCE,$MEMBER,$OWNER,'identity.private.read',3,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"revoked state without revoked timestamp rejected\" 3819 \"ck_c06_case_revocation\"\nreject \"$insert VALUES($A,$SEED,$BRANCH,$RESOURCE,$MEMBER,$OWNER,'identity.private.read',1,1,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 DAY)\" \"duplicate tenant/branch/resource/actor/action rejected\" 1062 \"uq_c06_case_actor_action\"\nreject \"UPDATE c06_case_resource_assignment SET tenant_id=$B,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"cross-tenant reparenting rejected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET branch_id=$OTHER_BRANCH,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"cross-branch reparenting rejected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET resource_id=$OTHER_RESOURCE,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"same-branch cross-resource reparenting rejected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET account_id=$OWNER,revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"assignment cannot silently transfer to coworker\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET action_id='cases.write',revision=2 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"action change rejected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET revision=0 WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revision rollback rejected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"DELETE FROM c06_case_resource_assignment WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"assignment cannot be deleted instead of revoked\" 1644 \"C06 case assignments are not deleted, only revoked\"\n\n"
    ],
    [
        "reject \"UPDATE c06_case_resource_assignment SET assignment_state=1,revision=revision+1,revoked_at_utc=NULL WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revocation cannot be resurrected\"\nreject \"UPDATE c06_case_resource_assignment SET revision=revision+1,revoked_at_utc=NULL WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revocation marker cannot be cleared\"\n",
        "reject \"UPDATE c06_case_resource_assignment SET assignment_state=1,revision=revision+1,revoked_at_utc=NULL WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revocation cannot be resurrected\" 1644 \"C06 case assignment identity or revocation immutable\"\nreject \"UPDATE c06_case_resource_assignment SET revision=revision+1,revoked_at_utc=NULL WHERE assignment_id=UNHEX('AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA51')\" \"revocation marker cannot be cleared\" 1644 \"C06 case assignment identity or revocation immutable\"\n"
    ]
]
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([
    [
        "        var isolation=request.Operation is \"privacy/review/catalog\" or \"privacy/review/inspect\" or \"privacy/review/prepare\" or \"privacy/review/confirm\"",
        "        var isolation=request.Operation is \"privacy/review/catalog\" or \"privacy/review/inspect\" or \"privacy/review/prepare\" or \"privacy/review/confirm\"\n            or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\""
    ],
    [
        "        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyReviewLedger PrivacyReviewLedger() => new(db, tx);",
        "        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyReviewLedger PrivacyReviewLedger() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);"
    ]
])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([
    [
        "            return await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);",
        "            return await C06ReviewTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Internal laboratory notice transition: deliberately no public HTTP mapping.\n        if (r.Operation is \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);"
    ]
])
# Exact read-only notice HTTP successor; preserve all previously reviewed paths.
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Review is independent of intake, delegation and platform roles.","        // Notice discovery is a separate read-only laboratory surface.\n        if (C06PrivacyNoticeHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy notice route inventory collision.\");\n        if (C06PrivacyNoticeHttpContract.Enabled)\n            foreach (var operation in C06PrivacyNoticeHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // Review is independent of intake, delegation and platform roles."],["        var expectedFields = review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];","        var notice = C06PrivacyNoticeHttpContract.TryFields(operation, out var noticeFields);\n        var expectedFields = notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"],["        if (review && !C06PrivacyReviewHttpContract.Enabled) return Results.NotFound();","        if (review && !C06PrivacyReviewHttpContract.Enabled) return Results.NotFound();\n        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();"],["            if (review)\n            {\n                if (!C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe))","            if (notice)\n            {\n                if (!C06PrivacyNoticeHttpContract.TryApply(operation, fields[\"requestId\"], result, out var noticeSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, noticeSafe, browserSession);\n                return noticeSafe.Allowed ? Results.Ok(noticeSafe.Value) : Results.Unauthorized();\n            }\n            if (review)\n            {\n                if (!C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe))"]])
HISTORICAL_EDITS["qa/c06_01_permissions_catalog_audit.py"].extend([["def verify_catalog(data, source, program):","def verify_privacy_notice_overlay(source):\n    path=ROOT/\"docs/c06/C06_11_CATALOGO_AVISOS_PRIVACIDAD_V1.json\"\n    contract_path=ROOT/\"backend/src/Crecisol.Api/Contracts/C06PrivacyNoticeHttpContract.cs\"\n    marker=\"foreach (var operation in C06PrivacyNoticeHttpContract.Operations)\"\n    if marker not in source:\n        need(not path.exists() and not contract_path.exists(),\"unregistered notice overlay\")\n        return\n    need(source.count(marker)==1 and path.is_file() and contract_path.is_file(),\"notice overlay missing\")\n    data=json.loads(path.read_text(encoding=\"utf-8\"))\n    contract=contract_path.read_text(encoding=\"utf-8\")\n    op=\"privacy/notice/read\"\n    pairs=re.findall(r'\\[\"([^\"]+)\"\\]\\s*=\\s*\\[([^\\]]*)\\]',contract)\n    need(len(pairs)==1 and pairs[0][0]==op and re.findall(r'\"([^\"]+)\"',pairs[0][1])==[\"requestId\"],\n         \"notice request contract drift\")\n    need(data[\"schema_version\"]==1 and data[\"authority\"]==\"DOCUMENTATION_ONLY_NOT_RUNTIME_AUTHORIZATION\" and\n         data[\"scope\"]==\"laboratory_own_notice_discovery_only\" and data[\"activated_normative\"]==[] and\n         data[\"feature_gate\"]==\"CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED=true_and_CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED=true_and_C05_LOCAL_IDENTITY_ENABLED=true_and_local_isolation\",\n         \"notice gate or premature normative activation\")\n    need(len(data[\"actions\"])==1,\"notice operation count drift\")\n    row=data[\"actions\"][0]\n    need(row=={\"operation_code\":op,\"action_id\":\"identity.privacy.notice.read\",\"http_method\":\"POST\",\n         \"http_route\":\"/api/v1/identity/\"+op,\"source_file\":SOURCE,\"realm\":\"tenant\",\n         \"authorization_from\":\"backend_only\",\"denied_payload\":\"empty\",\"cache_control\":\"no-store, private\",\n         \"required_fields\":[\"requestId\"],\"response_fields\":[\"requestId\",\"publicationId\",\"revision\",\"status\",\"recordedAtUtc\",\"disposition\"],\n         \"boundary\":\"exact_own_latest_current_recipient_notice_not_fulfilment\"},\"notice catalog boundary drift\")\n    for token in (\"if (C06PrivacyNoticeHttpContract.Enabled)\",marker,\n                  \"if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();\",\n                  'C06PrivacyNoticeHttpContract.TryApply(operation, fields[\"requestId\"], result, out var noticeSafe)',\n                  \"browserTransport.Receipt(context, operation, noticeSafe, browserSession)\",\n                  \"notice ? noticeFields! : review ? reviewFields!\",\n                  \"C06PrivacyNoticeHttpContract.Operations.Any(Operations.ContainsKey)\",\n                  \"C06PrivacyNoticeHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey)\",\n                  \"C06PrivacyNoticeHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains)\",\n                  \"C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains)\",\n                  \"C06PrivacyNoticeHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains)\"):\n        need(token in source,\"notice transport gate missing \"+token)\n    for token in ('GetEnvironmentVariable(\"CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED\")==\"true\"&&',\n                  'GetEnvironmentVariable(\"CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED\")==\"true\"',\n                  'Guid.TryParseExact(requestId,\"D\",out var selected)','r.RequestId!=selected',\n                  \"if(!result.Allowed)return true\",\"result.Value is not C06PrivacyNoticeReceipt\",\n                  \"r.PublicationId==Guid.Empty\",\"r.Revision<=0\",\"r.RecordedAtUtc.Offset!=TimeSpan.Zero\",\n                  'C06PrivacyResolutionStatus.EvidenceRequested=>\"evidence-requested\"',\n                  'C06PrivacyResolutionStatus.Deferred=>\"deferred\"',\n                  'C06PrivacyResolutionStatus.NonApplicabilityResponseRecorded=>\"non-applicability-recorded\"',\n                  \"if(status is null)return false\",\"r.Revision.ToString(CultureInfo.InvariantCulture)\",\n                  'disposition=\"pending\"'):\n        need(token in contract,\"notice closed projection missing \"+token)\n    need(\"JsonSerializer.Serialize\" not in contract and \"privacy/notice/prepare\" not in contract and\n         \"privacy/notice/confirm\" not in contract and \"AuthorityEvidenceId\" not in contract and\n         \"CategoryExecutionId\" not in contract,\"notice exposes execution or internal evidence\")\n\n\ndef verify_catalog(data, source, program):"],["    verify_privacy_review_overlay(source)\n    rows = data.get(\"api_actions\")","    verify_privacy_review_overlay(source)\n    verify_privacy_notice_overlay(source)\n    rows = data.get(\"api_actions\")"]])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';","import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';\nimport { decodePrivacyNotice, type PrivacyNoticeReceipt } from './privacy-notice-client.model';"],["  private async privacyReviewPost(operation:","  async privacyNotice(requestId:string):Promise<PrivacyNoticeReceipt>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/notice/read',{requestId});\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return decodePrivacyNotice(response,requestId);\n  }\n\n  private async privacyReviewPost(operation:"]])
# Exact successor-only ABAC quota-oracle separation; no server changes.
HISTORICAL_EDITS["qa/c05_operational_flow_e2e.mjs"]=[["  if (c06Abac) {\n    // Synthetic MySQL rows tested through the real Angular/Kestrel/C05 flow.\n    const coworker = accountId('approver@example.test');\n    const assignedCase = '30000000-0000-4000-8000-000000000001';\n    const unassignedCase = '30000000-0000-4000-8000-000000000002';\n    sql(`INSERT INTO c05_identity_private_resource VALUES\n      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${assignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-ASSIGNED-001'),\n      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${unassignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-UNASSIGNED-002');`);\n    check((await api('private/read', { branchId: branch, resourceId: assignedCase }, token)).status === 401,\n      'C06-04 same tenant and branch, coworker case denied without grant');\n    sql(`INSERT INTO c05_identity_resource_grant VALUES(\n      UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${actor}'),UUID_TO_BIN('${branch}',0),\n      NULL,2,'RESOURCE_READ',UNHEX('${coworker}'),\n      UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR,NULL,1);`);\n    check((await api('private/read', { branchId: branch, resourceId: assignedCase }, token)).status === 401,\n      'C06-04 broad branch grant alone cannot read a coworker case');\n    check((await api('private/read', { branchId: branch, resourceId: resource }, token)).status === 401,\n      'C06-04 duplicate matching owner and branch grants fail closed');\n    sql(`INSERT INTO c06_case_resource_assignment(\n      tenant_id,assignment_id,branch_id,resource_id,account_id,approved_by_account_id,\n      action_id,assignment_state,revision,issued_at_utc,expires_at_utc)\n      VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UUID_TO_BIN('${branch}',0),\n      UUID_TO_BIN('${assignedCase}',0),UNHEX('${actor}'),UNHEX('${coworker}'),\n      'identity.private.read',1,1,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);`);\n    const assignedRead = await api('private/read', { branchId: branch, resourceId: assignedCase }, token);\n    check(assignedRead.status === 200 && assignedRead.data?.reference === 'LOCAL-C06-ASSIGNED-001',\n      'C06-04 exact assignment allows only the intended coworker case');\n    check((await api('private/read', { branchId: branch, resourceId: unassignedCase }, token)).status === 401,\n      'C06-04 second coworker case in the same branch remains private');\n    check((await api('private/read', { branchId: otherBranch, resourceId: assignedCase }, token)).status === 401,\n      'C06-04 assignment cannot extend to another branch');\n    check((await api('private/read', { branchId: branch, resourceId: assignedCase }, token, 'tenant-b.example.test')).status === 401,\n      'C06-04 assignment cannot extend to another tenant');\n    sql(`UPDATE c06_case_resource_assignment\n      SET assignment_state=3,revision=revision+1,revoked_at_utc=UTC_TIMESTAMP(6)\n      WHERE tenant_id=UNHEX('${A}') AND resource_id=UUID_TO_BIN('${assignedCase}',0);`);\n    check((await api('private/read', { branchId: branch, resourceId: assignedCase }, token)).status === 401,\n      'C06-04 assignment revocation immediately denies future read');\n    sql(`UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6)\n      WHERE tenant_id=UNHEX('${A}') AND account_id=UNHEX('${actor}')\n        AND permission_code='RESOURCE_READ' AND scope_kind=2;`);\n    check((await api('private/read', { branchId: branch, resourceId: resource }, token)).status === 200,\n      'C06-04 original owner-only grant still works after broad grant revocation');\n  }\n","  if (c06Abac) {\n    // The positive owner-read and negative ABAC assertions must exercise\n    // authorization, not the independent rate limiter. Read real counters\n    // before the cohort, wait for a natural window if needed, and reject\n    // quota-contaminated results rather than retrying or clearing counters.\n    const abacBuckets=['peer:::ffff:127.0.0.1','tenant','route:private/read:::ffff:127.0.0.1']\n      .map(bucket=>createHmac('sha256',Buffer.from(keys.CRECISOL_C05_TOKEN_HMAC_KEY,'hex')).update('C05/quota:'+bucket).digest('hex'));\n    const abacWindow=()=>Number(sql('SELECT FLOOR(UNIX_TIMESTAMP()/60)'));\n    const abacPeaks=window=>{\n      assert.ok(Number.isSafeInteger(window)&&window>0,'invalid disposable quota window');\n      const columns=abacBuckets.map(bucket=>`COALESCE(MAX(CASE WHEN bucket_hmac=UNHEX('${bucket}') THEN attempts END),0)`);\n      const values=sql(`SELECT ${columns.join(',')} FROM c05_identity_attempt_quota WHERE window_utc>=${window}`).split('\\t').map(Number);\n      assert.ok(values.length===3&&values.every(value=>Number.isSafeInteger(value)&&value>=0),'invalid quota counter snapshot');\n      return values;\n    };\n    const limits=[80,400,40];\n    const capacity=[20,20,12];\n    let abacStart=abacWindow();\n    const room=()=>abacPeaks(abacStart).every((used,index)=>used+capacity[index]<=limits[index]);\n    for(let wait=0;wait<2&&!room();wait++){\n      console.log('INFO waiting for natural ABAC quota window; no counter or server clock changes');\n      await until(()=>abacWindow()>abacStart,'ABAC quota window rollover',70000);\n      abacStart=abacWindow();\n    }\n    assert.ok(room(),'ABAC cohort has no clean quota budget');\n    const abacRead=async(fields,host='tenant-a.example.test')=>{\n      const response=await api('private/read',fields,token,host);\n      const used=abacPeaks(abacStart);\n      assert.ok(used.every((value,index)=>value<=limits[index]),\n        'ABAC oracle contaminated by quota; peer/tenant/route='+used.join('/'));\n      return response;\n    };\n    // Synthetic MySQL rows tested through the real Angular/Kestrel/C05 flow.\n    const coworker = accountId('approver@example.test');\n    const assignedCase = '30000000-0000-4000-8000-000000000001';\n    const unassignedCase = '30000000-0000-4000-8000-000000000002';\n    sql(`INSERT INTO c05_identity_private_resource VALUES\n      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${assignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-ASSIGNED-001'),\n      (UNHEX('${A}'),UUID_TO_BIN('${branch}',0),UUID_TO_BIN('${unassignedCase}',0),UNHEX('${coworker}'),1,'LOCAL-C06-UNASSIGNED-002');`);\n    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,\n      'C06-04 same tenant and branch, coworker case denied without grant');\n    sql(`INSERT INTO c05_identity_resource_grant VALUES(\n      UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UNHEX('${actor}'),UUID_TO_BIN('${branch}',0),\n      NULL,2,'RESOURCE_READ',UNHEX('${coworker}'),\n      UTC_TIMESTAMP(6),UTC_TIMESTAMP(6)+INTERVAL 1 HOUR,NULL,1);`);\n    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,\n      'C06-04 broad branch grant alone cannot read a coworker case');\n    check((await abacRead({ branchId: branch, resourceId: resource })).status === 401,\n      'C06-04 duplicate matching owner and branch grants fail closed');\n    sql(`INSERT INTO c06_case_resource_assignment(\n      tenant_id,assignment_id,branch_id,resource_id,account_id,approved_by_account_id,\n      action_id,assignment_state,revision,issued_at_utc,expires_at_utc)\n      VALUES(UNHEX('${A}'),UUID_TO_BIN(UUID(),0),UUID_TO_BIN('${branch}',0),\n      UUID_TO_BIN('${assignedCase}',0),UNHEX('${actor}'),UNHEX('${coworker}'),\n      'identity.private.read',1,1,UTC_TIMESTAMP(6)-INTERVAL 1 MINUTE,UTC_TIMESTAMP(6)+INTERVAL 1 HOUR);`);\n    const assignedRead = await abacRead({ branchId: branch, resourceId: assignedCase });\n    check(assignedRead.status === 200 && assignedRead.data?.reference === 'LOCAL-C06-ASSIGNED-001',\n      'C06-04 exact assignment allows only the intended coworker case');\n    check((await abacRead({ branchId: branch, resourceId: unassignedCase })).status === 401,\n      'C06-04 second coworker case in the same branch remains private');\n    check((await abacRead({ branchId: otherBranch, resourceId: assignedCase })).status === 401,\n      'C06-04 assignment cannot extend to another branch');\n    check((await abacRead({ branchId: branch, resourceId: assignedCase }, 'tenant-b.example.test')).status === 401,\n      'C06-04 assignment cannot extend to another tenant');\n    sql(`UPDATE c06_case_resource_assignment\n      SET assignment_state=3,revision=revision+1,revoked_at_utc=UTC_TIMESTAMP(6)\n      WHERE tenant_id=UNHEX('${A}') AND resource_id=UUID_TO_BIN('${assignedCase}',0);`);\n    check((await abacRead({ branchId: branch, resourceId: assignedCase })).status === 401,\n      'C06-04 assignment revocation immediately denies future read');\n    sql(`UPDATE c05_identity_resource_grant SET revoked_at_utc=UTC_TIMESTAMP(6)\n      WHERE tenant_id=UNHEX('${A}') AND account_id=UNHEX('${actor}')\n        AND permission_code='RESOURCE_READ' AND scope_kind=2;`);\n    check((await abacRead({ branchId: branch, resourceId: resource })).status === 200,\n      'C06-04 original owner-only grant still works after broad grant revocation');\n    check(abacPeaks(abacStart).every((value,index)=>value<=limits[index]),\n      'C06-04 ABAC cohort ran independently of peer tenant and route quotas');\n  }\n"]]
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["            or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;","            or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;"],["        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);","        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged.","        // Internal role administration: no HTTP route or normative grant.\n        if (r.Operation is \"owner/roles/prepare\" or \"owner/roles/confirm\")\n            return await C06OwnerRoleTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged."]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["        // Only the isolated review operations need serializable latest-version\n        // range locks; preserve the existing transaction level elsewhere.","        // Isolated review and delegation provenance require serializable\n        // range locks; preserve the existing transaction level elsewhere."],["            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;","            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            or \"delegation/catalog\" or \"delegation/inspect\" or \"delegation/prepare\" or \"delegation/confirm\" or \"delegation/read\"\n            ?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;"],["        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);","        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06SubordinateCeilingSources EffectiveCeilingSources() => new(db, tx);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["return await C06ReadDelegatedCase(u, tenant, actor, account, member, session, factor, idle, r);","return await C06ReadDelegatedCase(u, tenant, actor, account, member, session, factor, idle, r, ct);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["            or \"owner/roles/prepare\" or \"owner/roles/confirm\"","            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            or \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\""]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged.","        // Internal ceiling administration: default-denied laboratory only, no HTTP route.\n        if (r.Operation is \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\")\n            return await C06OwnerCeilingTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Explicit C06-11 laboratory overlay; historical HTTP operations remain unchanged."]])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Owner administration is a separate, default-disabled laboratory\n        // surface. It neither registers a normative action nor confers authority.\n        if (C06OwnerAdminHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06OwnerAdminHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06OwnerAdminHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06OwnerAdminHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Owner administration route inventory collision.\");\n        foreach (var operation in C06OwnerAdminHttpContract.Operations.Where(C06OwnerAdminHttpContract.EnabledFor))\n        {\n            var selected = operation;\n            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface."],["        var expectedFields = notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];","        var ownerAdmin = C06OwnerAdminHttpContract.TryFields(operation, out var ownerFields);\n        var expectedFields = ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"],["        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();","        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();\n        if (ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)) return Results.NotFound();"],["                    if (review && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();","                    if (review && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();\n                    if (ownerAdmin && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();"],["            if (notice)\n            {","            if (ownerAdmin)\n            {\n                if (!C06OwnerAdminHttpContract.TryApply(operation, fields, result, out var ownerSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, ownerSafe, browserSession);\n                return ownerSafe.Allowed ? Results.Ok(ownerSafe.Value) : Results.Unauthorized();\n            }\n            if (notice)\n            {"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["            or \"owner/roles/prepare\" or \"owner/roles/confirm\"","            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            or \"owner/roles/catalog\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["        // Internal role administration: no HTTP route or normative grant.\n        if (r.Operation is \"owner/roles/prepare\" or \"owner/roles/confirm\")","        // Laboratory role administration: no normative grant.\n        if (r.Operation == \"owner/roles/catalog\")\n            return await C06OwnerRoleCatalogRead(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        if (r.Operation is \"owner/roles/prepare\" or \"owner/roles/confirm\")"])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';","import { decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, exactOwnerRoleChoice, type OwnerRoleChoice } from './delegation-client.model';\nimport { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';"],["  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{","  private async ownerRolePost(operation:'catalog'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('owner/roles/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async ownerRoleCatalog():Promise<readonly OwnerRoleChoice[]>{\n    return decodeOwnerRoleCatalog(await this.ownerRolePost('catalog',{}));\n  }\n  async ownerRolePrepare(choice:OwnerRoleChoice):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.ownerRolePost('prepare',exactOwnerRoleChoice(choice)));\n  }\n  async ownerRoleConfirm(choice:OwnerRoleChoice,challenge:string,code:string):Promise<void>{\n    decodeOwnerRoleReceipt(await this.ownerRolePost('confirm',{...exactOwnerRoleChoice(choice),challenge,code}),choice);\n  }\n\n  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-flow-views.component.ts"].extend([["import { DelegationEditorComponent } from './delegation-editor.component';","import { DelegationEditorComponent } from './delegation-editor.component';\nimport { OwnerRoleEditorComponent } from './owner-role-editor.component';"],["DelegationEditorComponent, PrivacyRequestsComponent, PrivacyReviewComponent],","DelegationEditorComponent, PrivacyRequestsComponent, PrivacyReviewComponent, OwnerRoleEditorComponent],"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].append(["  <cs-delegation-editor />\n  <cs-privacy-review />","  <cs-owner-role-editor />\n  <cs-delegation-editor />\n  <cs-privacy-review />"])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["            or \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\"","            or \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\"\n            or \"owner/ceilings/catalog\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["        // Internal ceiling administration: default-denied laboratory only, no HTTP route.\n        if (r.Operation is \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\")","        // Ceiling administration: default-denied laboratory only.\n        if (r.Operation == \"owner/ceilings/catalog\")\n            return await C06OwnerCeilingCatalogRead(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        if (r.Operation is \"owner/ceilings/prepare\" or \"owner/ceilings/confirm\")"])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, exactOwnerRoleChoice, type OwnerRoleChoice } from './delegation-client.model';","import { decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, exactOwnerRoleChoice, type OwnerRoleChoice, decodeOwnerCeilingPage, decodeOwnerCeilingReceipt, exactOwnerCeilingChoice, type OwnerCeilingChoice, type OwnerCeilingPage } from './delegation-client.model';"],["  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{","  private async ownerCeilingPost(operation:'catalog'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('owner/ceilings/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async ownerCeilingCatalog(cursor='start'):Promise<OwnerCeilingPage>{\n    return decodeOwnerCeilingPage(await this.ownerCeilingPost('catalog',{cursor}));\n  }\n  async ownerCeilingPrepare(choice:OwnerCeilingChoice):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.ownerCeilingPost('prepare',exactOwnerCeilingChoice(choice)));\n  }\n  async ownerCeilingConfirm(choice:OwnerCeilingChoice,challenge:string,code:string):Promise<void>{\n    decodeOwnerCeilingReceipt(await this.ownerCeilingPost('confirm',{...exactOwnerCeilingChoice(choice),challenge,code}),choice);\n  }\n\n  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-flow-views.component.ts"].extend([["import { OwnerRoleEditorComponent } from './owner-role-editor.component';","import { OwnerRoleEditorComponent } from './owner-role-editor.component';\nimport { OwnerCeilingEditorComponent } from './owner-ceiling-editor.component';"],["PrivacyReviewComponent, OwnerRoleEditorComponent],","PrivacyReviewComponent, OwnerRoleEditorComponent, OwnerCeilingEditorComponent],"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].extend([["  <cs-owner-role-editor />\n  <cs-delegation-editor />","  <cs-owner-role-editor />\n  <cs-owner-ceiling-editor />\n  <cs-delegation-editor />"]])
# Independent, default-off structured publication transport; preserve the read overlay.
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Structured publication has its own independent HTTP gate. The\n        // subject's read surface and the review overlay confer no resolver authority.\n        if (C06PrivacyNoticeWriteHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyNoticeWriteHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy notice publication route inventory collision.\");\n        if (C06PrivacyNoticeWriteHttpContract.Enabled)\n            foreach (var operation in C06PrivacyNoticeWriteHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // Notice discovery is a separate read-only laboratory surface."],["        var ownerAdmin = C06OwnerAdminHttpContract.TryFields(operation, out var ownerFields);\n        var expectedFields = ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];","        var ownerAdmin = C06OwnerAdminHttpContract.TryFields(operation, out var ownerFields);\n        var noticeWrite = C06PrivacyNoticeWriteHttpContract.TryFields(operation, out var noticeWriteFields);\n        var expectedFields = noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"],["        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();","        if (notice && !C06PrivacyNoticeHttpContract.Enabled) return Results.NotFound();\n        if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.Enabled) return Results.NotFound();"],["                    if (ownerAdmin && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();","                    if (ownerAdmin && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();\n                    if (noticeWrite && name == \"code\" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))\n                        return Results.BadRequest();"],["            if (notice)\n            {\n                if (!C06PrivacyNoticeHttpContract.TryApply","            if (noticeWrite)\n            {\n                if (!C06PrivacyNoticeWriteHttpContract.TryApply(operation, fields, result, out var publicationSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, publicationSafe, browserSession);\n                return publicationSafe.Allowed ? Results.Ok(publicationSafe.Value) : Results.Unauthorized();\n            }\n            if (notice)\n            {\n                if (!C06PrivacyNoticeHttpContract.TryApply"]])
# Validate publication input before calling the flow; leave the legacy parser intact.
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > (review && name == \"expectedRevision\" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }\n            }\n            finally { CryptographicOperations.ZeroMemory(bytes); }","                    // Publication revisions use the independent canonical Int64\n                    // parser below; preserve the historic limits for other routes.\n                    if (noticeWrite && name == \"expectedRevision\") continue;\n                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > (review && name == \"expectedRevision\" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }\n                if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n            }\n            finally { CryptographicOperations.ZeroMemory(bytes); }"])
# Independent exact-request notice inspection; preserve historical routing and transaction guards.
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["        // Internal laboratory notice transition: deliberately no public HTTP mapping.\n        if (r.Operation is \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\")","        // Isolated notice inspection/publication and separate subject read.\n        if (r.Operation is \"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\")"])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["            or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\"","            or \"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\""])
# Bounded resolver catalog: only isolated routing and serializable transaction additions.
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["\"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\"","\"privacy/notice/catalog\" or \"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["\"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\"","\"privacy/notice/catalog\" or \"privacy/notice/inspect\" or \"privacy/notice/prepare\" or \"privacy/notice/confirm\" or \"privacy/notice/read\""])
# Two independent API contracts share only the session-safe transport and institutional UI.
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { decodePrivacyNotice, type PrivacyNoticeReceipt } from './privacy-notice-client.model';","import { decodePrivacyNotice, decodeNoticePage, decodeNoticeCandidate, decodeNoticePublicationReceipt,\n  type PrivacyNoticeReceipt, type NoticePage, type NoticeCandidate, type NoticePublicationIntent, type NoticeOutcome } from './privacy-notice-client.model';"],["  private async privacyReviewPost(operation:'catalog'|'inspect'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/review/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async privacyReviewCatalog(cursor:string):Promise<ReviewPage>{\n    return decodeReviewPage(await this.privacyReviewPost('catalog',{cursor}));\n  }\n  async privacyReviewInspect(requestId:string):Promise<ReviewCandidate>{\n    return decodeReviewCandidate(await this.privacyReviewPost('inspect',{requestId}));\n  }\n  async privacyReviewPrepare(intent:ReviewIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyReviewPost('prepare',intent));\n  }\n  async privacyReviewConfirm(intent:ReviewIntent,challenge:string,code:string):Promise<ReviewReceipt>{\n    return decodeReviewReceipt(await this.privacyReviewPost('confirm',{...intent,challenge,code}),intent);\n  }\n\n","  // The review and notice resolver share transport/session lifecycle only.\n  // Their API contracts and independent backend authority remain separate.\n  private async privacyDecisionPost(scope:'review'|'notice',operation:'catalog'|'inspect'|'prepare'|'confirm',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/'+scope+'/'+operation,body);\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return response;\n  }\n  async privacyReviewCatalog(cursor:string):Promise<ReviewPage>{\n    return decodeReviewPage(await this.privacyDecisionPost('review','catalog',{cursor}));\n  }\n  async privacyReviewInspect(requestId:string):Promise<ReviewCandidate>{\n    return decodeReviewCandidate(await this.privacyDecisionPost('review','inspect',{requestId}));\n  }\n  async privacyReviewPrepare(intent:ReviewIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('review','prepare',intent));\n  }\n  async privacyReviewConfirm(intent:ReviewIntent,challenge:string,code:string):Promise<ReviewReceipt>{\n    return decodeReviewReceipt(await this.privacyDecisionPost('review','confirm',{...intent,challenge,code}),intent);\n  }\n\n  async privacyNoticeCatalog(cursor:string):Promise<NoticePage>{\n    return decodeNoticePage(await this.privacyDecisionPost('notice','catalog',{cursor}),cursor);\n  }\n  async privacyNoticeInspect(requestId:string):Promise<NoticeCandidate>{\n    const result=decodeNoticeCandidate(await this.privacyDecisionPost('notice','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('notice_publication_invalid');\n    return result;\n  }\n  async privacyNoticePrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('notice','prepare',intent));\n  }\n  async privacyNoticeConfirm(intent:NoticePublicationIntent,outcome:NoticeOutcome,challenge:string,code:string):Promise<PrivacyNoticeReceipt>{\n    return decodeNoticePublicationReceipt(await this.privacyDecisionPost('notice','confirm',{...intent,challenge,code}),intent,outcome);\n  }\n\n"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].append(["  <cs-privacy-review />","  <cs-privacy-review />\n  <cs-privacy-notice-resolver mode=\"notice\" />"])
HISTORICAL_EDITS["frontend/src/app/ui/institutional-modal/institutional-modal.component.css"]=[[".cs-modal__step-announcement {\n  position: absolute;\n  width: 1px;\n  height: 1px;\n  padding: 0;\n  margin: -1px;\n  overflow: hidden;\n  clip-path: inset(50%);\n  white-space: nowrap;\n  border: 0;\n}",".cs-modal__step-announcement {\n  position: absolute;\n  width: 1px;\n  height: 1px;\n  padding: 0;\n  margin: -1px;\n  overflow: hidden;\n  clip-path: inset(50%);\n  white-space: nowrap;\n  border: 0;\n}\n\n/* C06-11: opt-in compact wizard for short desktop/landscape viewports.\n   The default institutional dialog, native focus trap, security copy,\n   scroll region and 44px dismissal targets remain unchanged. */\n@media (min-width: 900px) and (min-height: 561px) and (max-height: 900px) {\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] {\n    width: min(calc(100% - 2rem), 52rem);\n    max-height: min(calc(100dvh - 2rem), 54rem);\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__header {\n    padding: .85rem 1.25rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__description {\n    margin-top: .35rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__content {\n    padding: .85rem 1.25rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__stepper {\n    margin-bottom: .7rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__steps > li {\n    padding: .5rem .7rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__footer {\n    display: grid;\n    grid-template-columns: minmax(0, 1fr) auto;\n    gap: .75rem;\n    padding: .55rem 1.25rem;\n  }\n  :host(.cs-modal-density-compact) .cs-modal[data-kind=\"wizard\"] .cs-modal__footer span {\n    min-width: 0;\n    max-width: none;\n  }\n}"]]
PATHS=PATHS | {"frontend/src/app/ui/institutional-modal/institutional-modal.component.css"}
PATHS=PATHS | {"frontend/src/app/ui/feedback/operation-feedback.component.ts","frontend/src/app/ui/feedback/operation-feedback.component.html"}
# Exact institutional feedback copy extension; preserve all other C05 behavior.
HISTORICAL_EDITS["frontend/src/app/ui/feedback/operation-feedback.component.ts"]=[["  readonly context = input('Operación segura');","  readonly context = input('Operación segura');\n  // Static flow-specific guidance; default copy remains unchanged for other callers.\n  readonly errorGuidance = input('');"]]
HISTORICAL_EDITS["frontend/src/app/ui/feedback/operation-feedback.component.html"]=[["{{ context() === 'Identidad de plataforma' ?","{{ errorGuidance() || (context() === 'Identidad de plataforma' ?"],["'Si la dificultad continúa, inténtalo más tarde o utiliza una opción de recuperación disponible.' }}","'Si la dificultad continúa, inténtalo más tarde o utiliza una opción de recuperación disponible.') }}"]]
HISTORICAL_MODS=frozenset(HISTORICAL_EDITS) | {"qa/c06_02_role_model_audit.py"}

def historical_product_end():
    end=reviewed_c07_successor_history()
    need(subprocess.run(["git","merge-base","--is-ancestor",BASE,end],cwd=ROOT).returncode==0,
         "missing ratified historical baseline")
    paths=git("diff","--name-only",BASE,end).splitlines()
    require_exact(paths)
    status=git("diff","--name-status","--no-renames",BASE,end).splitlines()
    expected={"M\t"+p if p in HISTORICAL_MODS else "A\t"+p for p in PATHS}
    need(len(status)==len(expected) and set(status)==expected,"unapproved path status")
    for path,pairs in HISTORICAL_EDITS.items():
        expected_text=git("show",BASE+":"+path)
        for old,new in pairs:
            need(expected_text.count(old)==1,"historical marker drift "+path)
            expected_text=expected_text.replace(old,new)
        need((git("show",end+":"+path) if end!="HEAD" else (ROOT/path).read_text(encoding="utf-8").strip())==expected_text,
             "historical audit modified beyond exact successor change: "+path)
    return BASE

HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["        // Laboratory role administration: no normative grant.","        if (r.Operation is \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant."])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["            or \"owner/roles/prepare\" or \"owner/roles/confirm\"","            or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\""])

HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Profile access is its own default-off subject-only projection.\n        if (C06PrivacyProfileAccessHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyProfileAccessHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy profile access route inventory collision.\");\n        if (C06PrivacyProfileAccessHttpContract.Enabled)\n            foreach (var operation in C06PrivacyProfileAccessHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // Notice discovery is a separate read-only laboratory surface."],["        var expectedFields = noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];","        var profileAccess = C06PrivacyProfileAccessHttpContract.TryFields(operation, out var profileAccessFields);\n        var expectedFields = profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"],["        if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.Enabled) return Results.NotFound();","        if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.Enabled) return Results.NotFound();\n        if (profileAccess && !C06PrivacyProfileAccessHttpContract.Enabled) return Results.NotFound();"],["                if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();","                if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (profileAccess && !C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();"],["            if (noticeWrite)\n            {","            if (profileAccess)\n            {\n                if (!C06PrivacyProfileAccessHttpContract.TryApply(operation, fields, result, out var profileAccessSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, profileAccessSafe, browserSession);\n                return profileAccessSafe.Allowed ? Results.Ok(profileAccessSafe.Value) : Results.Unauthorized();\n            }\n            if (noticeWrite)\n            {"]])

HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { createTotpQr } from './totp-setup-qr';","import { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';\nimport { createTotpQr } from './totp-setup-qr';"],["  // The review and notice resolver share transport/session lifecycle only.","  async privacyProfileAccess(requestId:string):Promise<PrivacyProfileAccess>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/profile-access/read',{requestId});\n    if(revision!==this.sessionRevision||context!==this.delegationContext()||this.state()!=='authenticated')\n      throw new Error('identity_unavailable');\n    return decodePrivacyProfileAccess(response,requestId);\n  }\n\n  // The review and notice resolver share transport/session lifecycle only."]])

HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["\"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"","\"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["\"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"","\"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\""])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Profile resolver has a separate opt-in surface from subject access.\n        if (C06PrivacyProfileResolverHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||\n            C06PrivacyProfileResolverHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy profile resolver route inventory collision.\");\n        if (C06PrivacyProfileResolverHttpContract.Enabled)\n            foreach (var operation in C06PrivacyProfileResolverHttpContract.Operations)\n            {\n                var selected = operation;\n                endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                    (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n            }\n        // Notice discovery is a separate read-only laboratory surface."],["        var expectedFields = profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];","        var profileResolver = C06PrivacyProfileResolverHttpContract.TryFields(operation, out var profileResolverFields);\n        var expectedFields = profileResolver ? profileResolverFields! : profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];"],["        if (profileAccess && !C06PrivacyProfileAccessHttpContract.Enabled) return Results.NotFound();","        if (profileAccess && !C06PrivacyProfileAccessHttpContract.Enabled) return Results.NotFound();\n        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();"],["                    if (noticeWrite && name == \"expectedRevision\") continue;","                    if (noticeWrite && name == \"expectedRevision\") continue;\n                    if (profileResolver && name == \"expectedRevision\") continue;"],["                if (profileAccess && !C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();","                if (profileAccess && !C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (profileResolver && !C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();"],["            if (profileAccess)\n            {","            if (profileResolver)\n            {\n                if (!C06PrivacyProfileResolverHttpContract.TryApply(operation, fields, result, out var profileResolverSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, profileResolverSafe, browserSession);\n                return profileResolverSafe.Allowed ? Results.Ok(profileResolverSafe.Value) : Results.Unauthorized();\n            }\n            if (profileAccess)\n            {"]])

HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["  type PrivacyNoticeReceipt, type NoticePage, type NoticeCandidate, type NoticePublicationIntent, type NoticeOutcome } from './privacy-notice-client.model';","  type PrivacyNoticeReceipt, type NoticePage, type NoticeCandidate, type NoticePublicationIntent, type NoticeOutcome,\n  decodeProfileResolverCandidate, decodeProfileResolverPage, decodeProfileResolverReceipt,\n  type ProfileResolverCandidate, type ProfileResolverPage, type ProfileResolverReceipt } from './privacy-notice-client.model';"],["privacyDecisionPost(scope:'review'|'notice',","privacyDecisionPost(scope:'review'|'notice'|'profile-access',"],["  async readPrivate(branchId: string, resourceId: string): Promise<void> {","  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{\n    return decodeProfileResolverPage(await this.privacyDecisionPost('profile-access','catalog',{cursor}),cursor);\n  }\n  async privacyProfileResolverInspect(requestId:string):Promise<ProfileResolverCandidate>{\n    const result=decodeProfileResolverCandidate(await this.privacyDecisionPost('profile-access','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('profile_publication_invalid');\n    return result;\n  }\n  async privacyProfileResolverPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-access','prepare',intent));\n  }\n  async privacyProfileResolverConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<ProfileResolverReceipt>{\n    return decodeProfileResolverReceipt(await this.privacyDecisionPost('profile-access','confirm',{...intent,challenge,code}),intent);\n  }\n\n  async readPrivate(branchId: string, resourceId: string): Promise<void> {"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].append(["  <cs-privacy-notice-resolver mode=\"notice\" />","  <cs-privacy-notice-resolver mode=\"notice\" />\n  <cs-privacy-profile-resolver mode=\"profile\" />"])

HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["    private readonly byte[] tokenKey, encryptionKey, loginKey, mailboxHmacKey;","    private readonly byte[] tokenKey, encryptionKey, loginKey, mailboxHmacKey;\n    private readonly Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys? rectificationKeys;"],["    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)","    // Explicit server-only composition, not registered in the default API.\n    public MySqlOperationalIdentityFlow(string trustedDsn, byte[] tokenKey,\n        byte[] encryptionKey, byte[] loginKey, IOperationalIdentityCrypto crypto, IOperationalPasskeyCrypto passkeys,\n        byte[] mailboxHmacKey, Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys rectificationKeys)\n        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)\n    {\n        try\n        {\n            ArgumentNullException.ThrowIfNull(rectificationKeys);\n            this.rectificationKeys=rectificationKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);\n        }\n        catch\n        {\n            Dispose();\n            throw;\n        }\n    }\n\n    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)"],["            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"","            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"\n            or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\""],["        CryptographicOperations.ZeroMemory(mailboxHmacKey);","        CryptographicOperations.ZeroMemory(mailboxHmacKey);\n        rectificationKeys?.Dispose();"],["        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);","        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationWriter RectificationWriter(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);\n        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationTerminal RectificationTerminal(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Laboratory role administration: no normative grant.","        // Internal-only exact rectification: no route or normative grant.\n        if (r.Operation is \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant."]])

HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\"","\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\"","\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\""])

PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileRectificationHttpContract.cs","docs/c06/C06_11_CATALOGO_RECTIFICACION_PERFIL_V1.json"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"","\"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\""]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["\"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"","\"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\""],["        // Internal-only exact rectification: no route or normative grant.","        // Isolated rectification, independently opt-in transport; no normative grant."]])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Rectification resolver and subject receipt are independently opt-in.\n        if (C06PrivacyProfileRectificationHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||\n            C06PrivacyProfileRectificationHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy rectification route inventory collision.\");\n        foreach (var operation in C06PrivacyProfileRectificationHttpContract.Operations)\n        {\n            if(!C06PrivacyProfileRectificationHttpContract.EnabledFor(operation))continue;\n            var selected=operation;\n            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface."],["        var expectedFields = profileResolver ? profileResolverFields! :","        var rectification = C06PrivacyProfileRectificationHttpContract.TryFields(operation, out var rectificationFields);\n        var expectedFields = rectification ? rectificationFields! : profileResolver ? profileResolverFields! :"],["        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();","        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();\n        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();"],["                    if (profileResolver && name == \"expectedRevision\") continue;","                    if (profileResolver && name == \"expectedRevision\") continue;\n                    if (rectification && name == \"expectedRevision\") continue;"],["                if (profileResolver && !C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();","                if (profileResolver && !C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (rectification && !C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();"],["            if (profileResolver)\n            {","            if (rectification)\n            {\n                if (!C06PrivacyProfileRectificationHttpContract.TryApply(operation, fields, result, out var rectificationSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, rectificationSafe, browserSession);\n                return rectificationSafe.Allowed ? Results.Ok(rectificationSafe.Value) : Results.Unauthorized();\n            }\n            if (profileResolver)\n            {"]])

HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["  type ProfileResolverCandidate, type ProfileResolverPage, type ProfileResolverReceipt } from './privacy-notice-client.model';","  type ProfileResolverCandidate, type ProfileResolverPage, type ProfileResolverReceipt,\n  decodeRectificationCandidate, decodeRectificationPage, decodeRectificationReceipt,\n  type RectificationCandidate, type RectificationPage, type RectificationReceipt } from './privacy-notice-client.model';"],["private async privacyDecisionPost(scope:'review'|'notice'|'profile-access',operation:'catalog'|'inspect'|'prepare'|'confirm',body:object)","private async privacyDecisionPost(scope:'review'|'notice'|'profile-access'|'profile-rectification',operation:'catalog'|'inspect'|'prepare'|'confirm'|'read',body:object)"],["  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{","  async privacyRectificationCatalog(cursor:string):Promise<RectificationPage>{\n    return decodeRectificationPage(await this.privacyDecisionPost('profile-rectification','catalog',{cursor}),cursor);\n  }\n  async privacyRectificationInspect(requestId:string):Promise<RectificationCandidate>{\n    const result=decodeRectificationCandidate(await this.privacyDecisionPost('profile-rectification','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('rectification_invalid');\n    return result;\n  }\n  async privacyRectificationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-rectification','prepare',intent));\n  }\n  async privacyRectificationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);\n  }\n  async privacyRectificationReceipt(requestId:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','read',{requestId}),requestId);\n  }\n\n  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{"]])

HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].extend([["<cs-privacy-profile-resolver mode=\"profile\" />","<cs-privacy-profile-resolver mode=\"profile\" />\n  <cs-privacy-rectification-resolver mode=\"rectification\" />"]])

PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationKeys.cs"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["    private readonly Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys? rectificationKeys;","    private readonly Crecisol.Infrastructure.Authorization.C06ProfileRectificationKeys? rectificationKeys;\n    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys? photoMinimizationKeys;"],["    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)","    // Explicit isolated composition. Do not register in the default API.\n    private MySqlOperationalIdentityFlow(string trustedDsn,byte[] tokenKey,byte[] encryptionKey,byte[] loginKey,\n        IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,byte[] mailboxHmacKey,\n        Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys photoKeys)\n        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)\n    {\n        try\n        {\n            ArgumentNullException.ThrowIfNull(photoKeys);\n            photoMinimizationKeys=photoKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);\n        }\n        catch{Dispose();throw;}\n    }\n\n    public static MySqlOperationalIdentityFlow CreatePhotoMinimizationLab(string trustedDsn,byte[] tokenKey,\n        byte[] encryptionKey,byte[] loginKey,IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,\n        byte[] mailboxHmacKey,Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys photoKeys)=>\n        new(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey,photoKeys);\n\n    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)"],["            or \"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"","            or \"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"\n            or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\""],["        rectificationKeys?.Dispose();","        rectificationKeys?.Dispose();\n        photoMinimizationKeys?.Dispose();"],["        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationTerminal RectificationTerminal(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);","        public Crecisol.Infrastructure.Authorization.MySqlC06ProfileRectificationTerminal RectificationTerminal(Func<byte[],string,byte[]> protect,Func<byte[],string,byte[]> unprotect) => new(db,tx,protect,unprotect);\n        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationWriter PhotoMinimizationWriter()=>new(db,tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationTerminal PhotoMinimizationTerminal()=>new(db,tx);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Laboratory role administration: no normative grant.","        // Isolated photo minimization: no HTTP mapping or normative grant.\n        if(r.Operation is \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant."]])

PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoMinimizationHttpContract.cs","docs/c06/C06_11_CATALOGO_SUPRESION_FOTO_V1.json"}
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["        // Notice discovery is a separate read-only laboratory surface.","        // Optional photo minimization resolver and receipt are separately opt-in.\n        if (C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy photo minimization route inventory collision.\");\n        foreach (var operation in C06PrivacyProfilePhotoMinimizationHttpContract.Operations)\n        {\n            if(!C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation))continue;\n            var selected=operation;\n            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface."],["        var expectedFields = rectification ? rectificationFields!","        var minimization = C06PrivacyProfilePhotoMinimizationHttpContract.TryFields(operation, out var minimizationFields);\n        var expectedFields = minimization ? minimizationFields! : rectification ? rectificationFields!"],["        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();","        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation)) return Results.NotFound();"],["                    if (rectification && name == \"expectedRevision\") continue;","                    if (rectification && name == \"expectedRevision\") continue;\n                    if (minimization && name == \"expectedRevision\") continue;"],["                if (rectification && !C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();","                if (rectification && !C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();"],["            if (rectification)\n            {\n                if (!C06PrivacyProfileRectificationHttpContract.TryApply(operation, fields, result, out var rectificationSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, rectificationSafe, browserSession);\n                return rectificationSafe.Allowed ? Results.Ok(rectificationSafe.Value) : Results.Unauthorized();\n            }\n","            if (rectification)\n            {\n                if (!C06PrivacyProfileRectificationHttpContract.TryApply(operation, fields, result, out var rectificationSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, rectificationSafe, browserSession);\n                return rectificationSafe.Allowed ? Results.Ok(rectificationSafe.Value) : Results.Unauthorized();\n            }\n            if (minimization)\n            {\n                if (!C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(operation, fields, result, out var minimizationSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, minimizationSafe, browserSession);\n                return minimizationSafe.Allowed ? Results.Ok(minimizationSafe.Value) : Results.Unauthorized();\n            }\n"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["            or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\"","            or \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\""]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Isolated photo minimization: no HTTP mapping or normative grant.\n        if(r.Operation is \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\")","        // Isolated photo minimization, independently opt-in transport; no normative grant.\n        if(r.Operation is \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\")"]])

HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["  type RectificationCandidate, type RectificationPage, type RectificationReceipt } from './privacy-notice-client.model';","  type RectificationCandidate, type RectificationPage, type RectificationReceipt,\n  decodePhotoMinimizationCandidate, decodePhotoMinimizationPage, decodePhotoMinimizationReceipt,\n  type PhotoMinimizationCandidate, type PhotoMinimizationPage, type PhotoMinimizationReceipt } from './privacy-notice-client.model';"],["scope:'review'|'notice'|'profile-access'|'profile-rectification',","scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization',"],["  async privacyRectificationCatalog(cursor:string):Promise<RectificationPage>{\n    return decodeRectificationPage(await this.privacyDecisionPost('profile-rectification','catalog',{cursor}),cursor);\n  }\n  async privacyRectificationInspect(requestId:string):Promise<RectificationCandidate>{\n    const result=decodeRectificationCandidate(await this.privacyDecisionPost('profile-rectification','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('rectification_invalid');\n    return result;\n  }\n  async privacyRectificationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-rectification','prepare',intent));\n  }\n  async privacyRectificationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);\n  }\n  async privacyRectificationReceipt(requestId:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','read',{requestId}),requestId);\n  }\n\n","  async privacyRectificationCatalog(cursor:string):Promise<RectificationPage>{\n    return decodeRectificationPage(await this.privacyDecisionPost('profile-rectification','catalog',{cursor}),cursor);\n  }\n  async privacyRectificationInspect(requestId:string):Promise<RectificationCandidate>{\n    const result=decodeRectificationCandidate(await this.privacyDecisionPost('profile-rectification','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('rectification_invalid');\n    return result;\n  }\n  async privacyRectificationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-rectification','prepare',intent));\n  }\n  async privacyRectificationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);\n  }\n  async privacyRectificationReceipt(requestId:string):Promise<RectificationReceipt>{\n    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','read',{requestId}),requestId);\n  }\n\n  async privacyPhotoMinimizationCatalog(cursor:string):Promise<PhotoMinimizationPage>{\n    return decodePhotoMinimizationPage(await this.privacyDecisionPost('profile-photo-minimization','catalog',{cursor}),cursor);\n  }\n  async privacyPhotoMinimizationInspect(requestId:string):Promise<PhotoMinimizationCandidate>{\n    const result=decodePhotoMinimizationCandidate(await this.privacyDecisionPost('profile-photo-minimization','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('photo_minimization_invalid');\n    return result;\n  }\n  async privacyPhotoMinimizationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-photo-minimization','prepare',intent));\n  }\n  async privacyPhotoMinimizationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<PhotoMinimizationReceipt>{\n    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);\n  }\n  async privacyPhotoMinimizationReceipt(requestId:string):Promise<PhotoMinimizationReceipt>{\n    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','read',{requestId}),requestId);\n  }\n\n"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].extend([["  <cs-privacy-rectification-resolver mode=\"rectification\" />","  <cs-privacy-rectification-resolver mode=\"rectification\" />\n  <cs-privacy-photo-minimization-resolver mode=\"minimization\" />"]])

# Explicit successor edits to historical identity files; no general HTTP routing.
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys? photoMinimizationKeys;","    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoMinimizationKeys? photoMinimizationKeys;\n    private readonly Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys? photoRestrictionKeys;"],["    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)","    // Explicit disposable laboratory only. No default DI or HTTP mapping.\n    private MySqlOperationalIdentityFlow(string trustedDsn,byte[] tokenKey,byte[] encryptionKey,byte[] loginKey,\n        IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,byte[] mailboxHmacKey,\n        Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys restrictionKeys)\n        : this(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey)\n    {\n        try\n        {\n            ArgumentNullException.ThrowIfNull(restrictionKeys);\n            var cfg=new MySqlConnectionStringBuilder(trustedDsn);\n            if(cfg.Server!=\"127.0.0.1\"||cfg.Port is 0 or 3306||\n               cfg.UserID is not (\"c06_privacy_notice_test\" or \"c06_privacy_notice_rollback_test\"))\n                throw new InvalidOperationException(\"Disposable photo restriction laboratory principal required.\");\n            photoRestrictionKeys=restrictionKeys.CloneFor(this.tokenKey,this.encryptionKey,this.loginKey,this.mailboxHmacKey);\n        }\n        catch{Dispose();throw;}\n    }\n\n    public static MySqlOperationalIdentityFlow CreatePhotoRestrictionLab(string trustedDsn,byte[] tokenKey,\n        byte[] encryptionKey,byte[] loginKey,IOperationalIdentityCrypto crypto,IOperationalPasskeyCrypto passkeys,\n        byte[] mailboxHmacKey,Crecisol.Infrastructure.Authorization.C06ProfilePhotoRestrictionKeys restrictionKeys)=>\n        new(trustedDsn,tokenKey,encryptionKey,loginKey,crypto,passkeys,mailboxHmacKey,restrictionKeys);\n\n    public async Task<OperationalIdentityResult> ExecuteAsync(OperationalIdentityRequest request, CancellationToken ct)"],["            or \"owner/roles/prepare\" or \"owner/roles/confirm\"","            or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\""],["        photoMinimizationKeys?.Dispose();","        photoMinimizationKeys?.Dispose();\n        photoRestrictionKeys?.Dispose();"],["        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationTerminal PhotoMinimizationTerminal()=>new(db,tx);","        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoMinimizationTerminal PhotoMinimizationTerminal()=>new(db,tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionTerminal PhotoRestrictionTerminal()=>new(db,tx);\n        public Task<Crecisol.Domain.Authorization.C06LockedProfilePhotoRestriction?> ReadPhotoRestrictionStateAsync(\n            Crecisol.Domain.Authorization.C06PrivacyReviewScope scope,DateTimeOffset now)=>\n            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(scope.Tenant,scope.Subject,now,ct);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Laboratory role administration: no normative grant.","        // Restriction ledger laboratory: deliberately no HTTP mapping or ordinary-treatment effect.\n        if(r.Operation is \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant."]])
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionKeys.cs","database/tests/c06_11_profile_photo_restriction_flow_fixture.sh"}
PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Profile.cs","database/migrations/050_c06_profile_photo_restriction_gate.sql","database/migrations/050_c06_profile_photo_restriction_gate.down.sql"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["            or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\"","            or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\"\n            or \"profile/read\" or \"profile/photo\" or \"profile/photo-upload\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\""],["            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(scope.Tenant,scope.Subject,now,ct);\n        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);","            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(scope.Tenant,scope.Subject,now,ct);\n        // The visible generated column is a schema capability, not mutable state.\n        // SELECT * LIMIT 0 reads metadata only and requires all-column SELECT.\n        // Never catch a database failure and interpret it as legacy schema.\n        public async Task<bool> PhotoRestrictionGateInstalledAsync()\n        {\n            if(tx.IsolationLevel!=IsolationLevel.Serializable)\n                throw new InvalidOperationException(\"Serializable photo restriction gate required.\");\n            await using var command=Command(\"SELECT * FROM c05_identity_scoped_profile LIMIT 0 FOR SHARE\",[]);\n            await using var reader=await command.ExecuteReaderAsync(ct);\n            var names=Enumerable.Range(0,reader.FieldCount).Select(reader.GetName).ToHashSet(StringComparer.Ordinal);\n            if(!new[]{\"tenant_id\",\"account_id\",\"protected_profile\",\"photo_state\",\"photo_png\",\"updated_at_utc\"}.All(names.Contains))\n                throw new InvalidOperationException(\"Photo profile schema unavailable.\");\n            return names.Contains(\"c06_photo_restriction_gate_version\");\n        }\n        public Task<Crecisol.Domain.Authorization.C06LockedProfilePhotoRestriction?> ReadPhotoRestrictionStateAsync(\n            Crecisol.Domain.Tenancy.TenantId tenant,Crecisol.Domain.Tenancy.TenantActorId subject,DateTimeOffset now)=>\n            new Crecisol.Infrastructure.Authorization.MySqlC06ProfilePhotoRestrictionState(db,tx).ReadLockedAsync(tenant,subject,now,ct);\n        public Crecisol.Infrastructure.Authorization.MySqlC06OwnerAuthoritySources OwnerAuthoritySources() => new(db, tx);"]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Profile.cs"]=[["using Crecisol.Application.Identity;\n\nnamespace Crecisol.Infrastructure.Identity;\n\npublic sealed partial class MySqlOperationalIdentityFlow\n{\n    private sealed record ScopedProfile(string DisplayName, string Language, string TimeZone);\n    private async Task<OperationalIdentityResult> Profile(Unit u, byte[] tenant, byte[] actor, OperationalIdentityRequest r, bool platformRealm = false)\n    {\n        // All identifiers below are closed server constants. No table, scope,\n        // owner, realm, or tenant identifier is accepted from a browser field.\n        var table = platformRealm ? \"c05_platform_scoped_profile\" : \"c05_identity_scoped_profile\";\n        var scope = platformRealm ? \"operator_id=@a\" : \"tenant_id=@t AND account_id=@a\";\n        var purpose = platformRealm ? \"platform-profile:\" + Hex(actor) : \"scoped-profile:\" + Hex(tenant) + Hex(actor);\n        var row = await u.One($\"SELECT * FROM {table} WHERE {scope} FOR UPDATE\", (\"t\", tenant), (\"a\", actor));\n        var profile = new ScopedProfile(\"\", \"es-HN\", \"America/Tegucigalpa\");\n        if (row is not null)\n        {\n            var plain = Unprotect(Bytes(row, \"protected_profile\"), purpose);\n            try { profile = JsonSerializer.Deserialize<ScopedProfile>(plain) ?? throw new InvalidOperationException(\"Profile unavailable.\"); }\n            finally { CryptographicOperations.ZeroMemory(plain); }\n        }\n        if (r.Operation == \"profile/read\") return new(true, new { profile.DisplayName, profile.Language, profile.TimeZone, hasPhoto = row is not null && Number(row, \"photo_state\") == 2 });\n        if (r.Operation == \"profile/photo\")","using Crecisol.Application.Identity;\nusing Crecisol.Domain.Authorization;\nusing MySqlConnector;\n\nnamespace Crecisol.Infrastructure.Identity;\n\npublic sealed partial class MySqlOperationalIdentityFlow\n{\n    private sealed record ScopedProfile(string DisplayName, string Language, string TimeZone);\n\n    // The gate is separate from identity authorization and resolver flags.\n    // The exact tenant/subject lookup stays locked through transaction commit.\n    private async Task<bool> MayProcessOrdinaryPhoto(Unit u,byte[] tenant,byte[] actor,\n        C06OptionalProfilePhotoTreatment treatment)\n    {\n        try\n        {\n            if(!await u.PhotoRestrictionGateInstalledAsync())\n                return photoRestrictionKeys is null; // historical pre-050 schema only\n            var clock=await u.One(\"SELECT UTC_TIMESTAMP(6) AS trusted_now_utc\");\n            if(clock is null)return false;\n            var now=Utc(clock,\"trusted_now_utc\");\n            var t=DbTenant(tenant);var a=DbActor(actor);\n            var locked=await u.ReadPhotoRestrictionStateAsync(t,a,now);\n            return C06ProfilePhotoRestrictionPolicy.MayProcess(treatment,t,a,locked,now);\n        }\n        catch(MySqlException ex) when(ex.Number is 1054 or 1142 or 1146)\n        {\n            // A missing relation, column or SELECT grant cannot authorize a photo.\n            return false;\n        }\n    }\n    private async Task<OperationalIdentityResult> Profile(Unit u, byte[] tenant, byte[] actor, OperationalIdentityRequest r, bool platformRealm = false)\n    {\n        // All identifiers below are closed server constants. No table, scope,\n        // owner, realm, or tenant identifier is accepted from a browser field.\n        var table = platformRealm ? \"c05_platform_scoped_profile\" : \"c05_identity_scoped_profile\";\n        var scope = platformRealm ? \"operator_id=@a\" : \"tenant_id=@t AND account_id=@a\";\n        var purpose = platformRealm ? \"platform-profile:\" + Hex(actor) : \"scoped-profile:\" + Hex(tenant) + Hex(actor);\n        if(r.Operation is not (\"profile/read\" or \"profile/photo\" or \"profile/photo-upload\" or \"profile/photo-remove\" or \"profile/save\"))\n            return new(false);\n        bool photoAllowed=true;\n        if(!platformRealm&&(r.Operation is \"profile/read\" or \"profile/photo\" or \"profile/photo-upload\"))\n        {\n            photoAllowed=await MayProcessOrdinaryPhoto(u,tenant,actor,r.Operation==\"profile/photo-upload\"\n                ?C06OptionalProfilePhotoTreatment.Upload:C06OptionalProfilePhotoTreatment.OrdinaryProjection);\n            if(!photoAllowed&&r.Operation!=\"profile/read\")return new(false);\n        }\n        // Blocked ordinary projection does not fetch photo bytes or its state.\n        var selectedColumns=r.Operation==\"profile/photo\"?\"protected_profile,photo_state,photo_png\":\n            r.Operation==\"profile/read\"&&photoAllowed?\"protected_profile,photo_state\":\"protected_profile\";\n        var row = await u.One($\"SELECT {selectedColumns} FROM {table} WHERE {scope} FOR UPDATE\", (\"t\", tenant), (\"a\", actor));\n        var profile = new ScopedProfile(\"\", \"es-HN\", \"America/Tegucigalpa\");\n        if (row is not null)\n        {\n            var plain = Unprotect(Bytes(row, \"protected_profile\"), purpose);\n            try { profile = JsonSerializer.Deserialize<ScopedProfile>(plain) ?? throw new InvalidOperationException(\"Profile unavailable.\"); }\n            finally { CryptographicOperations.ZeroMemory(plain); }\n        }\n        if (r.Operation == \"profile/read\") return new(true, new { profile.DisplayName, profile.Language, profile.TimeZone, hasPhoto = photoAllowed && row is not null && Number(row, \"photo_state\") == 2 });\n        if (r.Operation == \"profile/photo\")"]]
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Restriction ledger laboratory: deliberately no HTTP mapping or ordinary-treatment effect.\n        if(r.Operation is \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\")","            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Restriction ledger laboratory: no HTTP mapping; ordinary profile operations enforce the schema gate.\n        if(r.Operation is \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\")"]])
# Exact successor changes: restriction resolver, read-only receipt and existing UX.
PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoRestrictionHttpContract.cs","docs/c06/C06_11_CATALOGO_OPOSICION_FOTO_V1.json"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"\n            or \"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"\n            or \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\"\n            or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\"\n            or \"profile/read\" or \"profile/photo\" or \"profile/photo-upload\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            or \"owner/roles/catalog\"","            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"\n            or \"privacy/profile-rectification/catalog\" or \"privacy/profile-rectification/inspect\" or \"privacy/profile-rectification/prepare\" or \"privacy/profile-rectification/confirm\" or \"privacy/profile-rectification/read\"\n            or \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\"\n            or \"privacy/profile-photo-restriction/catalog\" or \"privacy/profile-photo-restriction/inspect\" or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\" or \"privacy/profile-photo-restriction/read\"\n            or \"profile/read\" or \"profile/photo\" or \"profile/photo-upload\"\n            or \"owner/roles/prepare\" or \"owner/roles/confirm\"\n            or \"owner/roles/catalog\""]])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].extend([["        // Isolated photo minimization, independently opt-in transport; no normative grant.\n        if(r.Operation is \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Restriction ledger laboratory: no HTTP mapping; ordinary profile operations enforce the schema gate.\n        if(r.Operation is \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant.\n        if (r.Operation == \"owner/roles/catalog\")","        // Isolated photo minimization, independently opt-in transport; no normative grant.\n        if(r.Operation is \"privacy/profile-photo-minimization/catalog\" or \"privacy/profile-photo-minimization/inspect\" or \"privacy/profile-photo-minimization/prepare\" or \"privacy/profile-photo-minimization/confirm\" or \"privacy/profile-photo-minimization/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Independent, default-denied restriction resolver and subject receipt.\n        if(r.Operation is \"privacy/profile-photo-restriction/catalog\" or \"privacy/profile-photo-restriction/inspect\" or \"privacy/profile-photo-restriction/prepare\" or \"privacy/profile-photo-restriction/confirm\" or \"privacy/profile-photo-restriction/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        // Laboratory role administration: no normative grant.\n        if (r.Operation == \"owner/roles/catalog\")"]])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].extend([["            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface.\n        if (C06PrivacyNoticeHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||","            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Optional photo restriction resolver and receipt are separately opt-in.\n        if (C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains) ||\n            C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Any(C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy photo restriction route inventory collision.\");\n        foreach (var operation in C06PrivacyProfilePhotoRestrictionHttpContract.Operations)\n        {\n            if(!C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation))continue;\n            var selected=operation;\n            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface.\n        if (C06PrivacyNoticeHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyNoticeHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||"],["        var profileResolver = C06PrivacyProfileResolverHttpContract.TryFields(operation, out var profileResolverFields);\n        var rectification = C06PrivacyProfileRectificationHttpContract.TryFields(operation, out var rectificationFields);\n        var minimization = C06PrivacyProfilePhotoMinimizationHttpContract.TryFields(operation, out var minimizationFields);\n        var expectedFields = minimization ? minimizationFields! : rectification ? rectificationFields! : profileResolver ? profileResolverFields! : profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";","        var profileResolver = C06PrivacyProfileResolverHttpContract.TryFields(operation, out var profileResolverFields);\n        var rectification = C06PrivacyProfileRectificationHttpContract.TryFields(operation, out var rectificationFields);\n        var minimization = C06PrivacyProfilePhotoMinimizationHttpContract.TryFields(operation, out var minimizationFields);\n        var restriction = C06PrivacyProfilePhotoRestrictionHttpContract.TryFields(operation, out var restrictionFields);\n        var expectedFields = restriction ? restrictionFields! : minimization ? minimizationFields! : rectification ? rectificationFields! : profileResolver ? profileResolverFields! : profileAccess ? profileAccessFields! : noticeWrite ? noticeWriteFields! : ownerAdmin ? ownerFields! : notice ? noticeFields! : review ? reviewFields! : privacy ? privacyFields! : delegated ? delegatedFields! : exceptional ? exceptionalFields! : Operations[operation];\n        // All identity responses, including denials and neutral receipts, are private.\n        context.Response.Headers.CacheControl = \"no-store, private\";\n        context.Response.Headers.Pragma = \"no-cache\";"],["        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();\n        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)) return Results.NotFound();\n        var browser = OperationalBrowserSessionTransport.IsBrowser(request);\n        try","        if (profileResolver && !C06PrivacyProfileResolverHttpContract.Enabled) return Results.NotFound();\n        if (rectification && !C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)) return Results.NotFound();\n        var browser = OperationalBrowserSessionTransport.IsBrowser(request);\n        try"],["                    if (profileResolver && name == \"expectedRevision\") continue;\n                    if (rectification && name == \"expectedRevision\") continue;\n                    if (minimization && name == \"expectedRevision\") continue;\n                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > (review && name == \"expectedRevision\" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }","                    if (profileResolver && name == \"expectedRevision\") continue;\n                    if (rectification && name == \"expectedRevision\") continue;\n                    if (minimization && name == \"expectedRevision\") continue;\n                    if (restriction && name == \"expectedRevision\") continue;\n                    if (name is \"minutes\" or \"expectedRevision\" &&\n                        (value.Length > (review && name == \"expectedRevision\" ? 19 : 10) || !value.All(char.IsAsciiDigit))) return Results.BadRequest();\n                }"],["                    return Results.BadRequest();\n                if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n            }\n            finally { CryptographicOperations.ZeroMemory(bytes); }\n            var peer = context.Connection.RemoteIpAddress?.MapToIPv6().ToString();","                    return Results.BadRequest();\n                if (minimization && !C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n            }\n            finally { CryptographicOperations.ZeroMemory(bytes); }\n            var peer = context.Connection.RemoteIpAddress?.MapToIPv6().ToString();"],["                if (browser) return browserTransport.Receipt(context, operation, minimizationSafe, browserSession);\n                return minimizationSafe.Allowed ? Results.Ok(minimizationSafe.Value) : Results.Unauthorized();\n            }\n            if (profileResolver)\n            {\n                if (!C06PrivacyProfileResolverHttpContract.TryApply(operation, fields, result, out var profileResolverSafe))","                if (browser) return browserTransport.Receipt(context, operation, minimizationSafe, browserSession);\n                return minimizationSafe.Allowed ? Results.Ok(minimizationSafe.Value) : Results.Unauthorized();\n            }\n            if (restriction)\n            {\n                if (!C06PrivacyProfilePhotoRestrictionHttpContract.TryApply(operation, fields, result, out var restrictionSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, restrictionSafe, browserSession);\n                return restrictionSafe.Allowed ? Results.Ok(restrictionSafe.Value) : Results.Unauthorized();\n            }\n            if (profileResolver)\n            {\n                if (!C06PrivacyProfileResolverHttpContract.TryApply(operation, fields, result, out var profileResolverSafe))"]])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["  decodeRectificationCandidate, decodeRectificationPage, decodeRectificationReceipt,\n  type RectificationCandidate, type RectificationPage, type RectificationReceipt,\n  decodePhotoMinimizationCandidate, decodePhotoMinimizationPage, decodePhotoMinimizationReceipt,\n  type PhotoMinimizationCandidate, type PhotoMinimizationPage, type PhotoMinimizationReceipt } from './privacy-notice-client.model';\nimport { decodeReviewPage, decodeReviewCandidate, decodeReviewReceipt, type ReviewIntent, type ReviewCandidate,\n  type ReviewPage, type ReviewReceipt } from './privacy-review-client.model';\nimport { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';","  decodeRectificationCandidate, decodeRectificationPage, decodeRectificationReceipt,\n  type RectificationCandidate, type RectificationPage, type RectificationReceipt,\n  decodePhotoMinimizationCandidate, decodePhotoMinimizationPage, decodePhotoMinimizationReceipt,\n  type PhotoMinimizationCandidate, type PhotoMinimizationPage, type PhotoMinimizationReceipt,\n  decodePhotoRestrictionCandidate, decodePhotoRestrictionPage, decodePhotoRestrictionReceipt,\n  type PhotoRestrictionCandidate, type PhotoRestrictionPage, type PhotoRestrictionReceipt } from './privacy-notice-client.model';\nimport { decodeReviewPage, decodeReviewCandidate, decodeReviewReceipt, type ReviewIntent, type ReviewCandidate,\n  type ReviewPage, type ReviewReceipt } from './privacy-review-client.model';\nimport { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';"],["  private csrfValue: string | null = null;\n  // Invalidate responses created under an older session or MFA enrollment.\n  private sessionRevision = 0;\n  private readonly delegationContextValue = signal(0);\n  readonly delegationContext = this.delegationContextValue.asReadonly();\n  // A later denial or decision invalidates older pending-approval responses.","  private csrfValue: string | null = null;\n  // Invalidate responses created under an older session or MFA enrollment.\n  private sessionRevision = 0;\n  private profilePhotoEpoch = 0;\n  private readonly delegationContextValue = signal(0);\n  readonly delegationContext = this.delegationContextValue.asReadonly();\n  // A later denial or decision invalidates older pending-approval responses."],["    await this.post('factor/recover-passkey', { token, newPassword }); this.clear();\n  }\n  async loadProfile(): Promise<void> {\n    const revision = this.sessionRevision;\n    const result = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});\n    if (revision !== this.sessionRevision || this.state() !== 'authenticated') return;\n    this.profile.set(result); this.photo.set('');\n    if (result.hasPhoto) {\n      const image = await this.post<{ png: string; mime: string; width: number; height: number }>('profile/photo', {});\n      if (revision !== this.sessionRevision || this.state() !== 'authenticated') return;\n      if (image.mime !== 'image/png' || image.width !== 64 || image.height !== 64 || image.png.length > 32768 || !/^[A-Za-z0-9+/=]+$/.test(image.png))\n        throw new Error('identity_unavailable');\n      this.photo.set('data:image/png;base64,' + image.png);","    await this.post('factor/recover-passkey', { token, newPassword }); this.clear();\n  }\n  async loadProfile(): Promise<void> {\n    const revision = this.sessionRevision, epoch = ++this.profilePhotoEpoch;\n    const result = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});\n    if (revision !== this.sessionRevision || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;\n    this.profile.set(result); this.photo.set('');\n    if (result.hasPhoto) {\n      const image = await this.post<{ png: string; mime: string; width: number; height: number }>('profile/photo', {});\n      if (revision !== this.sessionRevision || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;\n      if (image.mime !== 'image/png' || image.width !== 64 || image.height !== 64 || image.png.length > 32768 || !/^[A-Za-z0-9+/=]+$/.test(image.png))\n        throw new Error('identity_unavailable');\n      this.photo.set('data:image/png;base64,' + image.png);"],["    await this.post('profile/photo-upload', { pixels: await canonicalPhotoPixels(file) }); await this.loadProfile();\n  }\n\n  async removePhoto(): Promise<void> { await this.post('profile/photo-remove', {}); this.photo.set(''); }\n\n  async acceptTerms(): Promise<void> {\n    const terms = this.terms();","    await this.post('profile/photo-upload', { pixels: await canonicalPhotoPixels(file) }); await this.loadProfile();\n  }\n\n  async removePhoto(): Promise<void> { await this.post('profile/photo-remove', {}); ++this.profilePhotoEpoch; this.photo.set(''); }\n\n  async acceptTerms(): Promise<void> {\n    const terms = this.terms();"],["\n  // The review and notice resolver share transport/session lifecycle only.\n  // Their API contracts and independent backend authority remain separate.\n  private async privacyDecisionPost(scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization',operation:'catalog'|'inspect'|'prepare'|'confirm'|'read',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/'+scope+'/'+operation,body);","\n  // The review and notice resolver share transport/session lifecycle only.\n  // Their API contracts and independent backend authority remain separate.\n  private async privacyDecisionPost(scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization'|'profile-photo-restriction',operation:'catalog'|'inspect'|'prepare'|'confirm'|'read',body:object):Promise<unknown>{\n    const revision=this.sessionRevision,context=this.delegationContext();\n    if(this.state()!=='authenticated')throw new Error('identity_unavailable');\n    const response=await this.post<unknown>('privacy/'+scope+'/'+operation,body);"],["    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','read',{requestId}),requestId);\n  }\n\n  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{\n    return decodeProfileResolverPage(await this.privacyDecisionPost('profile-access','catalog',{cursor}),cursor);\n  }","    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','read',{requestId}),requestId);\n  }\n\n  async privacyPhotoRestrictionCatalog(cursor:string):Promise<PhotoRestrictionPage>{\n    return decodePhotoRestrictionPage(await this.privacyDecisionPost('profile-photo-restriction','catalog',{cursor}),cursor);\n  }\n  async privacyPhotoRestrictionInspect(requestId:string):Promise<PhotoRestrictionCandidate>{\n    const result=decodePhotoRestrictionCandidate(await this.privacyDecisionPost('profile-photo-restriction','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('photo_restriction_invalid');\n    return result;\n  }\n  async privacyPhotoRestrictionPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-photo-restriction','prepare',intent));\n  }\n  async privacyPhotoRestrictionConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<PhotoRestrictionReceipt>{\n    return decodePhotoRestrictionReceipt(await this.privacyDecisionPost('profile-photo-restriction','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);\n  }\n  async privacyPhotoRestrictionReceipt(requestId:string):Promise<PhotoRestrictionReceipt>{\n    const receipt=decodePhotoRestrictionReceipt(await this.privacyDecisionPost('profile-photo-restriction','read',{requestId}),requestId);\n    // A verified own receipt invalidates the ordinary photo already held in this session.\n    ++this.profilePhotoEpoch;this.photo.set('');\n    return receipt;\n  }\n\n  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{\n    return decodeProfileResolverPage(await this.privacyDecisionPost('profile-access','catalog',{cursor}),cursor);\n  }"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].extend([["  <cs-privacy-profile-resolver mode=\"profile\" />\n  <cs-privacy-rectification-resolver mode=\"rectification\" />\n  <cs-privacy-photo-minimization-resolver mode=\"minimization\" />\n  <!-- Permission details remain keyboard-accessible after the task-first queue. -->\n  <details class=\"identity-approval-context identity-policy-disclosure\">\n    <summary>Solo el servidor puede autorizar la consulta y las decisiones.</summary>","  <cs-privacy-profile-resolver mode=\"profile\" />\n  <cs-privacy-rectification-resolver mode=\"rectification\" />\n  <cs-privacy-photo-minimization-resolver mode=\"minimization\" />\n  <cs-privacy-photo-restriction-resolver mode=\"restriction\" />\n  <!-- Permission details remain keyboard-accessible after the task-first queue. -->\n  <details class=\"identity-approval-context identity-policy-disclosure\">\n    <summary>Solo el servidor puede autorizar la consulta y las decisiones.</summary>"]])
# Exact editorial correction; preserve the shared wizard's behavior and all historical contracts.
PATHS=PATHS | {"frontend/src/app/ui/institutional-modal/institutional-modal.component.html"}
HISTORICAL_EDITS["frontend/src/app/ui/institutional-modal/institutional-modal.component.html"]=[["No compartas códigos ni partes.","No compartas el código."]]
# Exact response to the independently observed own-profile UX contradiction.
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].extend([["import { Injectable, inject, signal } from '@angular/core';","import { Injectable, computed, inject, signal } from '@angular/core';"],["  readonly photo = signal('');","  readonly photo = signal('');\n  // Presentation only. A current, decoded own receipt can suppress a redundant\n  // photo action. Never use this hint to grant an operation or persist it.\n  private readonly photoRestrictionContext = signal<number | null>(null);\n  readonly photoRestrictionKnown = computed(() => this.state() === 'authenticated' &&\n    this.photoRestrictionContext() === this.delegationContext());\n  rememberOwnPhotoRestriction(context: number): void {\n    if (this.state() !== 'authenticated' || context !== this.delegationContext()) return;\n    ++this.profilePhotoEpoch; this.photo.set('');\n    this.photoRestrictionContext.set(context);\n  }"],["  async loadProfile(): Promise<void> {\n    const revision = this.sessionRevision, epoch = ++this.profilePhotoEpoch;\n    const result = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});\n    if (revision !== this.sessionRevision || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;\n    this.profile.set(result); this.photo.set('');\n    if (result.hasPhoto) {\n      const image = await this.post<{ png: string; mime: string; width: number; height: number }>('profile/photo', {});\n      if (revision !== this.sessionRevision || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;","  async loadProfile(): Promise<void> {\n    const revision = this.sessionRevision, context = this.delegationContext(), epoch = ++this.profilePhotoEpoch;\n    const result = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});\n    if (revision !== this.sessionRevision || context !== this.delegationContext() || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;\n    this.profile.set(result); this.photo.set('');\n    if (result.hasPhoto && !this.photoRestrictionKnown()) {\n      const image = await this.post<{ png: string; mime: string; width: number; height: number }>('profile/photo', {});\n      if (revision !== this.sessionRevision || context !== this.delegationContext() || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch || this.photoRestrictionKnown()) return;"],["  async uploadPhoto(file: File): Promise<void> {\n    await this.post('profile/photo-upload', { pixels: await canonicalPhotoPixels(file) }); await this.loadProfile();\n  }","  async uploadPhoto(file: File): Promise<void> {\n    const revision = this.sessionRevision, context = this.delegationContext();\n    const current = () => revision === this.sessionRevision && context === this.delegationContext() &&\n      this.state() === 'authenticated' && !this.photoRestrictionKnown();\n    if (!current()) throw new Error('identity_unavailable');\n    const pixels = await canonicalPhotoPixels(file);\n    if (!current()) throw new Error('identity_unavailable');\n    // The authenticated backend still decides every upload independently.\n    await this.post('profile/photo-upload', { pixels });\n    if (current()) await this.loadProfile();\n  }"],["    this.profile.set(null); this.photo.set('');","    this.profile.set(null); this.photo.set(''); this.photoRestrictionContext.set(null);"]])
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].extend([["<div class=\"institutional-task\">\n  <button type=\"button\" class=\"institutional-task__trigger\" [disabled]=\"busy() || identity.restoring()\" (click)=\"workspaceModal12.open()\">","@if (identity.photoRestrictionKnown()) {\n  <div class=\"institutional-task\">\n    <cs-ui-state kind=\"empty\" heading=\"Carga de fotografía restringida\"\n      message=\"Tu recibo de oposición confirma que no se permite añadir ni actualizar la fotografía en esta empresa.\" />\n  </div>\n} @else {\n<div class=\"institutional-task\">\n  <button type=\"button\" class=\"institutional-task__trigger\" [disabled]=\"busy() || identity.restoring()\" (click)=\"workspaceModal12.open()\">"],["  </cs-institutional-modal>\n</div>\n@if (identity.photo()) {\n<div class=\"institutional-task\">","  </cs-institutional-modal>\n</div>\n}\n@if (identity.photo()) {\n<div class=\"institutional-task\">"]])
HISTORICAL_MODS=frozenset(HISTORICAL_EDITS) | {"qa/c06_02_role_model_audit.py"}

# Exact isolated source and test harness; no new HTTP route.
PATHS=PATHS | {"database/migrations/051_c06_identity_membership_access_source.sql","database/migrations/051_c06_identity_membership_access_source.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06IdentityMembershipAccessSource.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/IdentityMembershipAccessSourceFixture.cs","database/tests/c06_11_identity_membership_access_source_fixture.sh"}

# Exact identity membership publication successor. No public HTTP registration.
PATHS=PATHS | {"database/migrations/052_c06_identity_membership_access_publication.sql","database/migrations/052_c06_identity_membership_access_publication.down.sql","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyIdentityMembershipAccess.cs","database/tests/c06_11_identity_membership_access_flow_fixture.sh"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"","            or \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\"\n            or \"privacy/identity-membership-access/catalog\" or \"privacy/identity-membership-access/inspect\" or \"privacy/identity-membership-access/prepare\" or \"privacy/identity-membership-access/confirm\" or \"privacy/identity-membership-access/read\""])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].append(["        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);","        public Crecisol.Infrastructure.Authorization.MySqlC06PrivacyResolutionSources PrivacyResolutionSources() => new(db, tx);\n        public Crecisol.Infrastructure.Authorization.MySqlC06IdentityMembershipAccessSource IdentityMembershipAccessSource()=>new(db,tx);"])
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs"].append(["        if (r.Operation is \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);","        if (r.Operation is \"privacy/profile-access/catalog\" or \"privacy/profile-access/inspect\" or \"privacy/profile-access/prepare\" or \"privacy/profile-access/confirm\" or \"privacy/profile-access/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);\n        if (r.Operation is \"privacy/identity-membership-access/catalog\" or \"privacy/identity-membership-access/inspect\" or \"privacy/identity-membership-access/prepare\" or \"privacy/identity-membership-access/confirm\" or \"privacy/identity-membership-access/read\")\n            return await C06NoticeTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);"])

# Exact 052 HTTP projection; no changes to the canonical permission catalogue.
PATHS=PATHS | {"backend/src/Crecisol.Api/Contracts/C06PrivacyIdentityMembershipAccessHttpContract.cs","docs/c06/C06_11_CATALOGO_ACCESO_IDENTIDAD_V1.json"}
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["        // Notice discovery is a separate read-only laboratory surface.","        // Exact membership resolver and subject data use independent default-off flags.\n        if (C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(Operations.ContainsKey) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06BreakglassOperations.ContainsKey) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06DelegationHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyRequestHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyReviewHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyNoticeHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyNoticeWriteHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06OwnerAdminHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileAccessHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileResolverHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfileRectificationHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfilePhotoMinimizationHttpContract.Operations.Contains) ||\n            C06PrivacyIdentityMembershipAccessHttpContract.Operations.Any(C06PrivacyProfilePhotoRestrictionHttpContract.Operations.Contains))\n            throw new InvalidOperationException(\"Privacy identity membership route inventory collision.\");\n        foreach (var operation in C06PrivacyIdentityMembershipAccessHttpContract.Operations)\n        {\n            if(!C06PrivacyIdentityMembershipAccessHttpContract.EnabledFor(operation))continue;\n            var selected=operation;\n            endpoints.MapPost(\"/api/v1/identity/\" + selected,\n                (HttpContext context, IOperationalIdentityFlow flow, CancellationToken ct) => Handle(context, flow, selected, ct));\n        }\n        // Notice discovery is a separate read-only laboratory surface."])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["        var expectedFields = restriction ? restrictionFields!","        var membershipAccess = C06PrivacyIdentityMembershipAccessHttpContract.TryFields(operation, out var membershipAccessFields);\n        var expectedFields = membershipAccess ? membershipAccessFields! : restriction ? restrictionFields!"])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["        if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation)) return Results.NotFound();","        if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation)) return Results.NotFound();\n        if (membershipAccess && !C06PrivacyIdentityMembershipAccessHttpContract.EnabledFor(operation)) return Results.NotFound();"])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["                    if (restriction && name == \"expectedRevision\") continue;","                    if (restriction && name == \"expectedRevision\") continue;\n                    if (membershipAccess && name == \"expectedRevision\") continue;"])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["                if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();","                if (restriction && !C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();\n                if (membershipAccess && !C06PrivacyIdentityMembershipAccessHttpContract.IsValidIntent(operation, fields))\n                    return Results.BadRequest();"])
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["            if (profileResolver)\n","            if (membershipAccess)\n            {\n                if (!C06PrivacyIdentityMembershipAccessHttpContract.TryApply(operation, fields, result, out var membershipSafe))\n                    return Results.Unauthorized();\n                if (browser) return browserTransport.Receipt(context, operation, membershipSafe, browserSession);\n                return membershipSafe.Allowed ? Results.Ok(membershipSafe.Value) : Results.Unauthorized();\n            }\n            if (profileResolver)\n"])

# Exact shared client successor, preserving previous profile and privacy flows.
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].append(["import { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';","import { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';\nimport {decodeIdentityMembershipCandidate,decodeIdentityMembershipPage,decodeIdentityMembershipReceipt,\n  decodePrivacyIdentityMembershipAccess,type IdentityMembershipCandidate,type IdentityMembershipPage,\n  type IdentityMembershipReceipt,type PrivacyIdentityMembershipAccess} from './privacy-notice-client.model';"])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].append(["scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization'|'profile-photo-restriction'","scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization'|'profile-photo-restriction'|'identity-membership-access'"])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].append(["  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{","  async privacyIdentityMembershipCatalog(cursor:string):Promise<IdentityMembershipPage>{\n    return decodeIdentityMembershipPage(await this.privacyDecisionPost('identity-membership-access','catalog',{cursor}),cursor);\n  }\n  async privacyIdentityMembershipInspect(requestId:string):Promise<IdentityMembershipCandidate>{\n    const result=decodeIdentityMembershipCandidate(await this.privacyDecisionPost('identity-membership-access','inspect',{requestId}));\n    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('identity_membership_invalid');\n    return result;\n  }\n  async privacyIdentityMembershipPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{\n    return decodeDelegationChallenge(await this.privacyDecisionPost('identity-membership-access','prepare',intent));\n  }\n  async privacyIdentityMembershipConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<IdentityMembershipReceipt>{\n    return decodeIdentityMembershipReceipt(await this.privacyDecisionPost('identity-membership-access','confirm',{...intent,challenge,code}),intent);\n  }\n  async privacyIdentityMembershipRead(requestId:string):Promise<PrivacyIdentityMembershipAccess>{\n    return decodePrivacyIdentityMembershipAccess(await this.privacyDecisionPost('identity-membership-access','read',{requestId}),requestId);\n  }\n\n  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{"])

# Shared workspace exposes only the newly verified resolver catalogue.
HISTORICAL_EDITS["frontend/src/app/pages/identity-workspace.component.html"].append(["  <cs-privacy-photo-restriction-resolver mode=\"restriction\" />","  <cs-privacy-photo-restriction-resolver mode=\"restriction\" />\n  <cs-privacy-identity-membership-resolver mode=\"membership\" />"])

PATHS=PATHS | {"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceFlow.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootApprovedRequestSource.cs","backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.RootGovernance.cs","backend/src/Crecisol.Application/Identity/C06RootGovernanceReceipt.cs","database/migrations/053_c06_root_approved_request.sql","database/migrations/053_c06_root_approved_request.down.sql"}
HISTORICAL_EDITS["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs"].extend([["    private async Task<OperationalIdentityResult> ExecuteCoreAsync(OperationalIdentityRequest request, CancellationToken ct)\n    {\n        await using var db = new MySqlConnection(dsn);","    private async Task<OperationalIdentityResult> ExecuteCoreAsync(OperationalIdentityRequest request, CancellationToken ct)\n    {\n        // Separate opt-in root composition; ordinary runtime principals cannot\n        // enter it and the dedicated root principal cannot enter ordinary C05.\n        if(request.Operation.StartsWith(\"platform/root-governance/\",StringComparison.Ordinal))\n            return await C06RootGovernance(request,ct);\n        if(rootGovernanceKeys is not null)return new(false);\n        await using var db = new MySqlConnection(dsn);"],["        photoRestrictionKeys?.Dispose();","        photoRestrictionKeys?.Dispose();\n        DisposeRootGovernanceKeys();"]])

def reviewed_c07_successor_history():
    if (ROOT/"docs/c07/C07_06_I02_SAST.md").is_file():
        from c07_06_i02_regression_scope import verify_historical_i19
        verify_historical_i19()
        return "e54ef0d837958555445198f1e802382ddbc73652"
    if (ROOT/"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md").is_file():
        from c07_03_i19_scope import verify_current, verify_historical_i16
        verify_current("C")
        verify_historical_i16()
        return "e54ef0d837958555445198f1e802382ddbc73652"
    if (ROOT/"docs/c07/C07_03_I16_CONTEXTO_OPERADOR.md").is_file():
        from c07_03_i16_scope import verify_current, verify_historical_i10
        verify_current("C")
        verify_historical_i10()
        return "e54ef0d837958555445198f1e802382ddbc73652"
    if (ROOT/"docs/c07/C07_03_I10_FRONTERA_HTTP.md").is_file():
        from c07_03_i10_scope import verify_historical_successor
        verify_historical_successor()
        return "e54ef0d837958555445198f1e802382ddbc73652"
    # No wildcard successor: exact I03 commit boundary, service changes and
    # audit routing are checked against the already integrated I02 tree.
    marker="docs/c07/C07_03_I03_SESION_INCIDENTES.md"
    i03_base="52de06f0a74c5f8b42b7b02ee99adbd2dd7b9ff4"
    if (ROOT/marker).is_file() and marker in git("diff","--name-only",i03_base,"HEAD").splitlines():
        from c07_03_i03_scope import require_successor
        require_successor()
        end="e54ef0d837958555445198f1e802382ddbc73652"
        need(git("merge-base",end,"HEAD")==end,"missing approved C06-11 history")
        return end
    return "HEAD"

def main():
    historical_product_end()
    end=reviewed_c07_successor_history()
    need(subprocess.run(["git","merge-base","--is-ancestor",BASE,end],cwd=ROOT).returncode==0,"missing verified base")
    paths=git("diff","--name-only",BASE,end).splitlines()
    require_exact(paths)
    if (ROOT/"docs/c07/C07_06_I02_SAST.md").is_file():
        from c07_06_i02_regression_scope import current_paths
        pr_paths=require_exact(current_paths())
    else:
        need(os.environ.get("GITHUB_EVENT_NAME")=="pull_request" and os.environ.get("GITHUB_BASE_REF")=="dev","only draft candidate PR to dev")
        pr_paths=require_exact(git("diff","--name-only","origin/dev...HEAD").splitlines())
    if frozenset(pr_paths)!=PATHS:
        for attack in (pr_paths[:-1],pr_paths+[pr_paths[0]],pr_paths+["backend/src/unreviewed.cs"],
                       pr_paths+["database/migrations/unreviewed.sql"]):
            try:
                require_exact(attack)
            except AssertionError:
                continue
            raise AssertionError("post-integration scope mutation passed")
    need(set(git("log","--format=","--name-only","--no-renames",BASE+".."+end).splitlines())-{""} <= PATHS,"historic scope drift")
    for path in ("backend/src/Crecisol.Domain/Authorization/C06PreparedRoleSnapshot.cs",
                 "backend/src/Crecisol.Application/Authorization/InspectPreparedTenantRoles.cs",
                 "database/migrations/019_c06_prepared_roles.sql",
                 "backend/src/Crecisol.Domain/Tenancy/C06CaseAbacPolicy.cs",
                 "docs/c06/C06_01_CATALOGO_ACCIONES.json",
                 "docs/c06/C06_02_MATRIZ_ROLES_CAPACIDADES.json",
                 "docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"historical source changed: "+path)
    # The successor router itself must be the only permitted change to the
    # legacy auditor. Compare against the ratified version, not markers.
    old=git("show",BASE+":qa/c06_02_role_model_audit.py")
    if (ROOT/"docs/c07/C07_06_I02_SAST.md").is_file():
        from c07_06_i02_regression_scope import historical_route_text
        current=historical_route_text("qa/c06_02_role_model_audit.py").strip()
    else:
        current=(ROOT/"qa/c06_02_role_model_audit.py").read_text(encoding="utf-8").strip()
    marker='    # Explicit sequential successor: preserve every other historical audit.'
    insertion='    if "docs/c06/C06_11_DELEGACION_EFECTIVA_DISENO_Y_POLITICA.md" in changed:\n        from c06_11_delegated_role_scope import require_exact\n        require_exact(changed)\n        return changed\n'
    need(old.count(marker)==1 and current==old.replace(marker,marker+"\n"+insertion.rstrip("\n")),
         "historical auditor modified beyond exact successor routing")
    for attack in (paths[:-1],paths+[paths[0]],paths+["frontend/src/unreviewed.ts"],
                   paths+["backend/src/Crecisol.Api/Unreviewed.cs"],
                   paths+["database/migrations/unreviewed.sql"],
                   paths+["docs/CRECISOL_DOCUMENTO_MAESTRO_UNICO.docx"]):
        try:
            require_exact(attack)
        except AssertionError:
            continue
        raise AssertionError("scope mutation passed")
    up=(ROOT/"database/migrations/024_c06_delegated_role_ledger.sql").read_text(encoding="utf-8")
    down=(ROOT/"database/migrations/024_c06_delegated_role_ledger.down.sql").read_text(encoding="utf-8")
    import re
    sql=re.sub(r"(?m)^\s*--[^\n]*$", "", up)
    # Quoted error messages may contain the word grant; inspect executable SQL.
    def no_authority_change(source):
        unquoted=re.sub(r"'(?:''|[^'])*'", "''", source)
        return re.search(r"\b(?:GRANT|ALTER\s+TABLE|DROP\s+TABLE)\b",unquoted,re.I) is None
    need(no_authority_change(sql),"new ledger changes old privileges/schema")
    confirmation=(ROOT/"database/migrations/025_c06_delegation_confirmation.sql").read_text(encoding="utf-8")
    executable=re.sub(r"(?m)^\s*--[^\n]*$", "", confirmation)
    need(no_authority_change(executable),"confirmation migration expands legacy privileges/schema")
    need(git("rev-parse","b66f5bd4e746c23b79ed468f06ee5a9ce26cfb53:database/migrations/024_c06_delegated_role_ledger.sql")==git("rev-parse","HEAD:database/migrations/024_c06_delegated_role_ledger.sql"),"approved ledger changed")
    for invariant in ("uq_c06_dcf_token","fk_c06_dcf_member","fk_c06_dcf_session","trg_c06_dcf_consume","trg_c06_dcf_no_delete","TIMESTAMPDIFF(MICROSECOND"):
        need(invariant in executable,"missing confirmation invariant "+invariant)
    transport=read_text=(ROOT/"backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs").read_text(encoding="utf-8")
    from c06_01_permissions_catalog_audit import verify_delegation_overlay
    verify_delegation_overlay(transport)
    from c06_01_permissions_catalog_audit import verify_privacy_requests_overlay,verify_privacy_review_overlay,verify_privacy_notice_overlay
    verify_privacy_requests_overlay(transport)
    verify_privacy_review_overlay(transport)
    verify_privacy_notice_overlay(transport)
    privacy_ui=(ROOT/"frontend/src/app/pages/privacy-requests.component.ts").read_text(encoding="utf-8")
    privacy_template=(ROOT/"frontend/src/app/pages/privacy-requests.component.html").read_text(encoding="utf-8")
    for invariant in ("privacyRequests('start')","privacyPrepare(intent)","privacyConfirm(intent,proof.challenge,code)",
                      "this.intent=null","this.challenge.set(null)","this.identity.delegationContext()"):
        need(invariant in privacy_ui,"privacy portal missing "+invariant)
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML"):
        need(forbidden not in privacy_ui and forbidden not in privacy_template,"privacy portal persists or injects private values")
    need('@if (available())' in privacy_template and 'autocomplete="one-time-code"' in privacy_template and
         "Evaluación pendiente" in privacy_template,"privacy portal gate or assessment presentation missing")
    privacy_source=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyRequests.cs").read_text(encoding="utf-8")
    privacy_sql=(ROOT/"database/migrations/027_c06_privacy_requests.sql").read_text(encoding="utf-8")
    need(no_authority_change(re.sub(r"(?m)^\s*--[^\n]*$", "",privacy_sql)),"privacy migration expands authority")
    for invariant in ("tenant_id=@t AND account_id=@a","PrivacyBinding(selection,context,stepFactor)",
                      "CryptographicOperations.FixedTimeEquals","await AcceptTotp(","consumed_at_utc=@now",
                      "INSERT INTO c06_privacy_request","Protect(plain,","existing[\"consumed_at_utc\"] is not DBNull"):
        need(invariant in privacy_source,"privacy intake missing "+invariant)
    for forbidden in ("DELETE FROM","UPDATE c05_identity_private_resource","HasCurrentTerms(","c06_delegation_lab_entitlement",
                      "SELECT protected_detail"):
        need(forbidden not in privacy_source,"privacy intake performs unauthorized disposition or gate")
    for invariant in ("uq_c06_pr_key","fk_c06_pr_intent","ck_c06_pr_initial","trg_c06_pr_no_update","trg_c06_pr_no_delete"):
        need(invariant in privacy_sql,"privacy SQL missing "+invariant)
    editor=(ROOT/"frontend/src/app/pages/delegation-editor.component.ts").read_text(encoding="utf-8")
    template=(ROOT/"frontend/src/app/pages/delegation-editor.component.html").read_text(encoding="utf-8")
    client=(ROOT/"frontend/src/app/identity/identity-api.service.ts").read_text(encoding="utf-8")
    for invariant in ("delegationCatalog('start')","delegationInspect(row)","delegationPrepare(intent)",
                      "delegationConfirm(intent,proof.challenge,code)","this.intent=null","this.challenge.set(null)",
                      "this.identity.delegationContext()"):
        need(invariant in editor,"missing editor protection "+invariant)
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML"):
        need(forbidden not in editor and forbidden not in template,"editor persists or injects private values")
    successor_context=(ROOT/"docs/c07/C07_03_I19_CUOTAS_Y_DEPENDENCIA.md").is_file()
    need('@if (available())' in template and 'autocomplete="one-time-code"' in template and
         privileged_client_context(client,"delegationPost",successor_context),"editor capability or session gate missing")
    if successor_context:
        verify_successor_context_mutations(client)
    need(git("rev-parse","ade79ca72b353824fe46ee98782b2390111446ac:docs/c06/C06_11_CATALOGO_DELEGACION_V2.json")==git("rev-parse","HEAD:docs/c06/C06_11_CATALOGO_DELEGACION_V2.json"),"v2 HTTP overlay changed")
    catalog=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegationCatalog.cs").read_text(encoding="utf-8")
    for invariant in ("c.tenant_id=@t AND c.actor_membership_id=@m","LIMIT 9 FOR SHARE","batch<DelegationCandidateBatchLimit",
                      'Operation="delegation/inspect"',"Protect(plain,purpose)","Unprotect(envelope,purpose)",
                      'Number(session,"session_revision")',"entitlementRevision.ToString","u.Subject=originalSubject"):
        need(invariant in catalog,"catalog missing "+invariant)
    for forbidden in ("u.Run(","AcceptTotp(","ledger.AppendAsync(","ledger.AppendCycleAsync(","SELECT display_reference","protected_profile"):
        need(forbidden not in catalog,"catalog writes authority or loads private content")
    need(git("rev-parse","472806a84508ae947f45b097280abbaafabb46c1:docs/c06/C06_11_CATALOGO_DELEGACION_V1.json")==git("rev-parse","HEAD:docs/c06/C06_11_CATALOGO_DELEGACION_V1.json"),"v1 HTTP overlay changed")
    inspection_source=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Delegation.cs").read_text(encoding="utf-8")
    inspection=inspection_source.split("        if(inspecting)\n",1)[1].split("        if(!CanPrepareCycle(e,head))",1)[0]
    for invariant in ("ExpectedRoleRevision=e.RoleRevision","ExpectedGrantRevision=existing?.Revision??0",
                      "CanPrepareCycle(e with","},head);","if(!canAssign && !canRevoke) return new(false)",
                      "new C06DelegationInspection"):
        need(invariant in inspection,"inspection bypass "+invariant)
    for forbidden in ("u.Run(","AcceptTotp(","ledger.AppendAsync(","ledger.AppendCycleAsync(","Token()","display_reference"):
        need(forbidden not in inspection,"inspection writes authority or loads private content")
    need("C06DelegationHttpContract.Enabled" in transport and
         "C06DelegationHttpContract.TryApply(operation, result, out var delegationSafe)" in transport,
         "unreviewed delegation HTTP exposure")
    wire=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/DelegationWireFixture.cs").read_text(encoding="utf-8")
    tests=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/Program.cs").read_text(encoding="utf-8")
    for invariant in ('app.MapLocalOperationalIdentity()', '127.0.0.1:0','UseCookies=false','UseProxy=false'):
        need(invariant in wire,"wire fixture missing "+invariant)
    for invariant in ('HTTP negative matrix leaves authority unchanged','HTTP recipient exact reference',
                      'HTTP projection denial strips arbitrary payload','HTTP projection rejects extra private fields',
                      'await WireDenied("delegation/read",readFields,HttpStatusCode.Unauthorized,subjectToken,browser:true)'):
        need(invariant in tests,"wire oracle missing "+invariant)
    candidate=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Delegation.cs").read_text(encoding="utf-8")
    for invariant in ("CRECISOL_C06_DELEGATION_LAB_ENABLED", "HasCurrentTerms(u,tenant,actor)", "C06ScopedRoleDelegationPolicy.CanPrepare(e)", "Number(count,\"pending\")>=3", "CryptographicOperations.FixedTimeEquals(", "await AcceptTotp(u,actor,stepFactor,s.Code!,activate:false)", "await ledger.AppendCycleAsync(proved"):
        need(invariant in candidate,"delegation confirmation missing "+invariant)
    need(candidate.index("CryptographicOperations.FixedTimeEquals(")<candidate.index("await AcceptTotp(")<candidate.index("UPDATE c06_delegation_confirmation SET consumed_at_utc=@now")<candidate.index("await ledger.AppendCycleAsync(proved"),"confirmation proof/write sequence drift")
    provenance=(ROOT/"database/migrations/026_c06_delegation_authority.sql").read_text(encoding="utf-8")
    need(no_authority_change(re.sub(r"(?m)^\s*--[^\n]*$", "", provenance)),"provenance migration expands historical authority")
    need(git("rev-parse","4267ea67dbf69f5c37fae1a2fd368cc8fe21d44e:database/migrations/025_c06_delegation_confirmation.sql")==git("rev-parse","HEAD:database/migrations/025_c06_delegation_confirmation.sql"),"approved confirmation migration changed")
    reader=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegatedRead.cs").read_text(encoding="utf-8")
    for invariant in ("JOIN c06_delegation_authority", "v.grant_id IS NULL","src.grant_revision=a.source_revision",
                      "ent.revision=a.entitlement_revision","x.owner_account_id=a.owner_account_id",
                      "sa.security_revision=a.subject_account_revision","ia.security_revision=a.issuer_account_revision",
                      "c.revision=g.ceiling_revision","role.revision=g.role_revision","sources.Count!=1"):
        need(invariant in reader,"missing delegated read invariant "+invariant)
    need(reader.index("C06CaseAbacPolicy.Allows(proof)")<reader.index("SELECT display_reference"),"private content selected before delegated ABAC")
    need(candidate.index("await ledger.AppendCycleAsync(proved")<candidate.index("INSERT INTO c06_delegation_authority"),"provenance written outside confirmed issuance")
    for forbidden in ("GRANT SELECT ON sample TO sample_role",
                      "ALTER TABLE sample ADD COLUMN unsafe INT",
                      "DROP TABLE sample"):
        need(not no_authority_change(sql+"\n"+forbidden+";"),"dangerous DDL mutation accepted")
    need(no_authority_change("SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='C06 grant immutable';"),
         "quoted error message incorrectly treated as a privilege grant")
    for invariant in ("uq_c06_dg_scope","fk_c06_dc_actor","fk_c06_dc_resource","fk_c06_dg_issuer_scope",
                      "fk_c06_dv_exact","trg_c06_dg_no_update","trg_c06_dv_no_delete","ck_c06_dg_no_self",
                      "NEW.expires_at_utc<=c.valid_until_utc","NEW.expires_at_utc<=s.expires_at_utc"):
        need(invariant in sql,"missing ledger invariant "+invariant)
    need("IF EXISTS(SELECT 1 FROM c06_delegation_revocation)" in down and
         "ledger not empty; preserve history" in down,"unsafe down migration")
    for path in ("database/operations/c05_local_runtime_role.sql","database/operations/c06_04_local_runtime_role.sql"):
        need(git("rev-parse",BASE+":"+path)==git("rev-parse","HEAD:"+path),"runtime grant source changed")
    # 028 evolves only the isolated ledger; no privilege grant, old guard
    # replacement or destructive migration of historical rows is authorized.
    cycle=(ROOT/"database/migrations/028_c06_delegation_cycle_head.sql").read_text(encoding="utf-8")
    cycle_down=(ROOT/"database/migrations/028_c06_delegation_cycle_head.down.sql").read_text(encoding="utf-8")
    def cycle_executable(source):
        return re.sub(r"'(?:''|[^'])*'", "''", re.sub(r"(?m)^\s*--[^\n]*$", "",source))
    for migration in (cycle,cycle_down):
        executable_cycle=cycle_executable(migration)
        need(not re.search(r"\b(?:GRANT|REVOKE|TRUNCATE|DELETE\s+FROM|DROP\s+DATABASE|CREATE\s+USER|ALTER\s+USER)\b",executable_cycle,re.I),
             "lifecycle migration expands privileges or erases history")
        need(set(re.findall(r"\bALTER\s+TABLE\s+(\w+)",executable_cycle,re.I))=={"c06_delegation_grant","c06_delegation_revocation"},
             "lifecycle migration alters another table")
    for invariant in ("uq_c06_dg_generation","uq_c06_dg_head_ref","fk_c06_dch_exact","ck_c06_dch_revision",
                      "MOD(revision,2)=1","9223372036854775805","COALESCE(v.revision,g.revision)",
                      "AFTER INSERT ON c06_delegation_grant","AFTER INSERT ON c06_delegation_revocation",
                      "AND role_id=NEW.role_id AND revision=NEW.revision-1","AND issuance_revision=NEW.revision-2",
                      "terminal_at_utc<=NEW.issued_at_utc","AND revision=NEW.expected_revision",
                      "AND terminal_at_utc IS NULL","IF ROW_COUNT()<>1"):
        need(invariant in cycle,"lifecycle SQL invariant missing "+invariant)
    need(cycle.count("IF ROW_COUNT()<>1")==2 and "DROP TRIGGER" not in cycle,
         "original ledger guards must remain installed")
    need("WHERE revision<>1" in cycle_down and "WHERE expected_revision<>1 OR revision<>2" in cycle_down and
         "NOT(h.terminal_at_utc<=>v.revoked_at_utc)" in cycle_down and
         cycle_down.index("CALL c06_cycle_assert_representable();")<cycle_down.index("DROP TABLE c06_delegation_cycle_head;"),
         "lifecycle down must reject unrepresentable history before destructive DDL")
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(cycle_down),re.I))=={"c06_delegation_cycle_head"},
         "lifecycle down must not drop ledger history")
    domain=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06ScopedRoleDelegationPolicy.cs").read_text(encoding="utf-8")
    for invariant in ("CanPrepareReissue","DecideReissue","ValidTerminalHead","previous.RevokedAtUtc is null",
                      "head.GrantId != previous.GrantId","head.Revision != intent.ExpectedGrantRevision",
                      "head.Revision % 2 != 0","newGrantId == head.GrantId","terminalReissue:true"):
        need(invariant in domain,"domain lifecycle invariant missing "+invariant)
    harness=(ROOT/"database/tests/c06_11_delegated_role_mysql.sh").read_text(encoding="utf-8")
    workflow=(ROOT/".github/workflows/c06-11-delegated-role-policy.yml").read_text(encoding="utf-8")
    for invariant in ("exactly one concurrent reissue","head rolls back with new grant",
                      "restricted writer rollback preserves head","refused down preserves all grants",
                      "foreign colliding head unchanged","no MFA proof manufactured"):
        need(invariant in harness,"lifecycle runtime oracle missing "+invariant)
    need("C06_DELEGATION_LIFECYCLE_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "lifecycle SQL suite not wired into CI")
    ledger=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06DelegationLedger.cs").read_text(encoding="utf-8")
    for invariant in ("AppendCycleAsync","ReadCycleEvidenceAsync","ORDER BY g.revision DESC LIMIT 1 FOR SHARE",
                      "current.Grant != evidence.Existing || current.Head != expectedHead",
                      "C06ScopedRoleDelegationPolicy.DecideReissue(evidence, current.Head, grantId)",
                      "head.Evidence.GrantId != grant.GrantId","head.TerminalAtUtc != grant.RevokedAtUtc",
                      "head.Revision != decision.NextRevision","CRECISOL/C06/delegation/intent/v2",
                      "writer.Write(Key(cycleHead.GrantId))"):
        need(invariant in ledger,"isolated lifecycle adapter missing "+invariant)
    for invariant in ("await ledger.ReadCycleEvidenceAsync(intent,ct)","C06ScopedRoleDelegationPolicy.CanPrepareReissue(e,head)",
                      "if(!CanPrepareCycle(e,head)) return new(false)",
                      "await ledger.AppendCycleAsync(proved,head,DbId(sessionId),tokenKey,s.Reason,ct)",
                      "if(appended is null)","g.grant_id=@grant","g.revision=@revision",
                      "appended.Value.ToByteArray(true)","checked(intent.ExpectedGrantRevision+1)",
                      "Digests(e,sessionId,tokenKey,reason,true,head)","CRECISOL/C06/delegation/confirmation/v4"):
        need(invariant in candidate,"operational lifecycle guard missing "+invariant)
    need("ledger.AppendAsync(" not in candidate and "ledger.ReadEvidenceAsync(" not in candidate and
         "AND g.revision=1" not in candidate,"legacy issuance fallback in cycle-aware overlay")
    for invariant in ("FROM c06_delegation_cycle_head h","g.grant_id=h.grant_id","g.subject_membership_id=h.subject_membership_id",
                      "g.revision=h.issuance_revision","h.revision=g.revision","h.terminal_at_utc IS NULL","MOD(g.revision,2)=1"):
        need(invariant in reader,"effective read missing cycle guard "+invariant)
    for invariant in ("LEFT JOIN c06_delegation_cycle_head h","g.grant_id=h.grant_id","g.revision=h.issuance_revision",
                      "h.terminal_at_utc=v.revoked_at_utc","h.revision=v.revision","h.revision=g.revision+1",
                      "MOD(h.revision,2)=0","h.revision=g.revision","c06-delegation-catalog/v3"):
        need(invariant in catalog,"catalog missing cycle guard "+invariant)
    http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06DelegationHttpContract.cs").read_text(encoding="utf-8")
    client=(ROOT/"frontend/src/app/identity/delegation-client.model.ts").read_text(encoding="utf-8")
    for invariant in ("inspection.GrantRevision%2!=0","inspection.GrantRevision%2!=1","inspection.GrantRevision>long.MaxValue-3",
                      "inspection.GrantRevision>long.MaxValue-2","inspection.GrantRevision.ToString(CultureInfo.InvariantCulture)"):
        need(invariant in http,"HTTP lifecycle projection missing "+invariant)
    need("catalog.Items.Count!=8 || cursor.Length!=136" in http and
         "r['items'].length !== 8 || !cursor(r['nextCursor'])" in client and
         "HTTP projection denies empty page with continuation" in tests and
         "HTTP projection denies short page with continuation" in tests and
         "HTTP projection accepts full valid page with continuation" in tests and
         "C06 catalog decoder rejects continuation on incomplete pages" in (ROOT/"frontend/tests/c06-delegation-editor.spec.ts").read_text(encoding="utf-8"),
         "HTTP and client must reject incomplete continuation pages")
    for invariant in ("cycleRevision","BigInt(v)","n<=9223372036854775804n","n<=9223372036854775805n","n%2n===0n","n%2n===1n"):
        need(invariant in client,"client lifecycle precision missing "+invariant)
    for invariant in ("late provenance failure rolls back head and reissue","late reissue rollback does not consume MFA",
                      "original recipient session reads only newly authorized generation","old reissue and revocation replay denied after commit",
                      "all five successful transitions have distinct consumed confirmation and audit"):
        need(invariant in tests,"real lifecycle HTTP oracle missing "+invariant)
    for principal in ("flow","rollback","fixture"):
        need("GRANT SELECT ON crecisol_c05.c06_delegation_cycle_head TO 'c06_delegation_"+principal+"_test'" in harness,
             "fixture cycle head SELECT missing")
    need("GRANT SELECT,INSERT ON crecisol_c05.c06_delegation_cycle_head" not in harness,
         "runtime writer may not modify derived head directly")
    need("C06_DELEGATION_LIFECYCLE_TESTS=1 C06_DELEGATION_CYCLE_WRITER_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "lifecycle .NET writer not wired into real MySQL suite")
    writer_test=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8")
    for invariant in ("forged head rejected by actual independent read","terminal reissue replay denied",
                      "old revoke cannot target later generation","caller rollback includes derived head"):
        need(invariant in writer_test,"cycle writer oracle missing "+invariant)
    assessment=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06PrivacyRequestPolicy.cs").read_text(encoding="utf-8")
    review_up=(ROOT/"database/migrations/029_c06_privacy_review_ledger.sql").read_text(encoding="utf-8")
    review_down=(ROOT/"database/migrations/029_c06_privacy_review_ledger.down.sql").read_text(encoding="utf-8")
    review_tests=(ROOT/"database/tests/c06_11_privacy_review_fixture.sh").read_text(encoding="utf-8")
    review_tables={"c06_privacy_review_policy","c06_privacy_review_basis","c06_privacy_review_authority","c06_privacy_review_event"}
    review_exec=cycle_executable(review_up)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",review_exec,re.I))==review_tables,
         "review migration must only create four isolated tables")
    need(no_authority_change(review_exec) and not re.search(
         r"\b(?:INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE|CREATE\s+USER|CREATE\s+ROLE|ALTER\s+USER)\b",
         review_exec,re.I),"review migration seeds authority or modifies existing data")
    need(review_up.count("CREATE TRIGGER ")==review_up.count("END$$")==12,
         "review ledger trigger coverage or delimiters changed")
    for invariant in ("q.account_id<>r.reviewer_account_id","p.withdrawn_at_utc IS NULL",
                      "b.revision=NEW.basis_revision","nb.revision>b.revision","np.revision>p.revision",
                      "nr.revision>r.revision","prev.reviewer_account_id<>NEW.reviewer_account_id",
                      "prev.reviewer_membership_id<>NEW.reviewer_membership_id","prev.authority_id<>NEW.authority_id",
                      "pa.valid_from_utc<=prev.recorded_at_utc","prev.recorded_at_utc<pa.valid_until_utc",
                      "prev.outcome_code=NEW.outcome_code","pa.revoked_at_utc IS NULL",
                      "newer.revision>pa.revision","b.revision>prev.basis_revision",
                      "b.hold_state=2 OR b.retention_state=3","trg_c06_pre_no_update",
                      "trg_c06_pre_no_delete","fk_c06_pre_previous","uq_c06_pre_intent"):
        need(invariant in review_up,"review SQL invariant missing "+invariant)
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(review_down),re.I))==review_tables and
         review_down.index("CALL c06_privacy_review_assert_empty();")<review_down.index("DROP TABLE"),
         "review down must reject before dropping any populated history")
    for table in review_tables:
        need("EXISTS(SELECT 1 FROM "+table+")" in review_down,"review down does not protect "+table)
    for invariant in ("C06PrivacyAssessmentPolicy","p.CurrentApproved","b.CurrentVerified",
                      "a.Reviewer!=s.Subject","previous.Reviewer==a.Reviewer",
                      "proof.Intent==i","proof.SessionId==e.SessionId","proof.ConsumedAtUtc==now",
                      "b.Revision<=previous.BasisRevision","previous.Outcome!=i.Outcome",
                      'b.Scope.Right=="erase"',"C06PrivacyReviewOutcome.NeedsEvidence","C06PrivacyReviewOutcome.Deferred"):
        need(invariant in assessment,"review domain guard missing "+invariant)
    need("C06PrivacyAssessmentPolicy" not in privacy_source and "c06_privacy_review_" not in privacy_source,
         "review candidate must not alter operational intake before proof integration")
    need('source "$ROOT/database/tests/c06_11_privacy_review_fixture.sh"' in harness and
         "bash -n database/tests/c06_11_privacy_review_fixture.sh" in workflow,
         "review persistence oracle not connected to real disposable fixture")
    for invariant in ("no default legal policy","no default reviewer authority","foreign request cannot enter assessment",
                      "same actor cannot attest own assessment","one concurrent attestation winner",
                      "independent new authority positive control rolled back","independent new authority event rolled back",
                      "reassigned assessment authority rolled back","reassigned assessment event denied",
                      "SQL independent attestation rejects reused authority identity",
                      "original reviewer revoked before attestation","withdrawing newest policy cannot restore old version",
                      "intake principal cannot read review ledger","refused reversal preserves all review events",
                      "assessment never mutates intake receipts","no disposition or private record deletion"):
        need(invariant in review_tests,"review SQL oracle missing "+invariant)
    review_writer=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06PrivacyReviewLedger.cs").read_text(encoding="utf-8")
    review_writer_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/PrivacyReviewWriterFixture.cs").read_text(encoding="utf-8")
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable",
                      "C06PrivacyAssessmentPolicy.Decide(evidence,Guid.NewGuid())","MatchesCurrentAsync(evidence,ct)",
                      "ORDER BY revision DESC LIMIT 1 FOR SHARE","ORDER BY r.revision DESC LIMIT 1 FOR SHARE",
                      "account_id=@subject","approval_ref=@approval","verification_ref=@verification",
                      "r.authority_ref=@reference","m.approval_revision=r.membership_revision",
                      "ac.security_revision=r.account_revision","await ReadLatestAsync(scope,ct)==e.Previous",
                      "await ReadLatestAsync(decision.Scope,ct)!=decision","INSERT INTO c06_privacy_review_event",
                      "CRECISOL/C06/privacy-review/intent/v1"):
        need(invariant in review_writer,"review writer exact evidence guard missing "+invariant)
    need("CommitAsync(" not in review_writer and "SELECT *" not in review_writer and
         "MySqlC06PrivacyReviewLedger" not in privacy_source,
         "review writer may not commit caller transaction, select arbitrary content or activate intake")
    for invariant in ("weak transaction isolation denied","forged policy approval reference denied by SQL comparison",
                      "falsified cleared hold denied by actual evidence","independent latest event comparison rejects altered history",
                      "independent attestation persisted","caller rollback removes all uncommitted events",
                      "writer cannot read private request detail","writer cannot administer authority"):
        need(invariant in review_writer_tests,"review writer test oracle missing "+invariant)
    need("C06_PRIVACY_REVIEW_WRITER_TESTS=1" in review_tests and
         "GRANT SELECT (tenant_id,request_id,account_id,right_code,category_code,identity_state,submitted_at_utc)" in review_tests and
         "actual writer rollback leaves SQL fixture empty" in review_tests,
         "real isolated review writer fixture not wired or missing column restriction")
    review_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyReview.cs").read_text(encoding="utf-8")
    review_mfa_test=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/PrivacyReviewMfaFixture.cs").read_text(encoding="utf-8")
    review_proof=(ROOT/"database/migrations/030_c06_privacy_review_confirmation.sql").read_text(encoding="utf-8")
    review_proof_down=(ROOT/"database/migrations/030_c06_privacy_review_confirmation.down.sql").read_text(encoding="utf-8")
    review_mfa_fixture=(ROOT/"database/tests/c06_11_privacy_review_mfa_fixture.sh").read_text(encoding="utf-8")
    proof_tables={"c06_privacy_review_confirmation","c06_privacy_review_provenance"}
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",cycle_executable(review_proof),re.I))==proof_tables and
         no_authority_change(cycle_executable(review_proof)),"review proof migration scope or authority drift")
    need(review_proof.count("CREATE TRIGGER ")==review_proof.count("END$$")==6,
         "review proof trigger coverage changed")
    for invariant in ("uq_c06_prc_factor_step","f.last_accepted_step=NEW.accepted_step",
                      "c.intent_hmac=e.intent_hmac","c.consumed_at_utc=e.recorded_at_utc",
                      "p.event_revision=e.previous_revision AND p.event_id=e.previous_event_id",
                      "trg_c06_prc_no_delete","trg_c06_prv_no_update","trg_c06_prv_no_delete"):
        need(invariant in review_proof,"review proof SQL guard missing "+invariant)
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(review_proof_down),re.I))==proof_tables and
         review_proof_down.index("CALL c06_privacy_review_proof_assert_empty();")<review_proof_down.index("DROP TABLE") and
         all("EXISTS(SELECT 1 FROM "+table+")" in review_proof_down for table in proof_tables),
         "review proof down must preserve all history")
    for invariant in ("CRECISOL_C06_PRIVACY_REVIEW_LAB_ENABLED","ParseReview(r)","q.account_id<>@a",
                      "au.reviewer_membership_id=@m","ORDER BY revision DESC LIMIT 1 FOR SHARE",
                      "ledger.ReadLatestAsync(scope,ct)","if(provenance is null)return new(false)",
                      "ResolveC06TenantContextFromLockedRows","ledger.CanPrepareAsync(evidence,ct)",
                      "ReviewBinding(digest,factor,stepFactor,evidence)","CryptographicOperations.FixedTimeEquals",
                      "await AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false)",
                      "SET consumed_at_utc=@now,accepted_step=@step","ledger.AppendAsync(proved",
                      "INSERT INTO c06_privacy_review_provenance"):
        need(invariant in review_flow,"review flow guard missing "+invariant)
    ordered=("CryptographicOperations.FixedTimeEquals","await AcceptTotp(","SET consumed_at_utc=@now,accepted_step=@step",
             "ledger.AppendAsync(proved","INSERT INTO c06_privacy_review_provenance")
    need([review_flow.index(s) for s in ordered]==sorted(review_flow.index(s) for s in ordered),
         "review flow consumption order changed")
    need("C06PrivacyReviewHttpContract.TryApply(operation, result, out var reviewSafe)" in transport and
         "CommitAsync(" not in review_flow and "UPDATE c06_privacy_request" not in review_flow and
         "DELETE FROM" not in review_flow,
         "review operation must use closed HTTP projection and never perform disposition")
    for invariant in ("other session of same actor cannot consume proof","incorrect real TOTP denied",
                      "late review provenance failure rolls back MFA, confirmation, event and audit",
                      "first reviewer cannot attest own assessment","independent second reviewer commits with actual MFA",
                      "exactly two proven review events and successful audits","review never fulfils or mutates original request"):
        need(invariant in review_mfa_test,"review MFA test oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_privacy_review_mfa_fixture.sh"' in review_tests and
         "C06_PRIVACY_REVIEW_MFA_TESTS=1" in review_mfa_fixture and
         "bash -n database/tests/c06_11_privacy_review_mfa_fixture.sh" in workflow,
         "review MFA fixture not wired")
    queue=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyReviewCatalog.cs").read_text(encoding="utf-8")
    queue_index=(ROOT/"database/migrations/031_c06_privacy_review_queue_index.sql").read_text(encoding="utf-8")
    queue_down=(ROOT/"database/migrations/031_c06_privacy_review_queue_index.down.sql").read_text(encoding="utf-8")
    for invariant in ("ReviewPageSize=3","r.tenant_id=@t AND r.reviewer_account_id=@a AND r.reviewer_membership_id=@m",
                      "r.account_revision=@ar AND r.membership_revision=@mr","newer.revision>r.revision",
                      "r.request_id>@last","ORDER BY r.request_id LIMIT 4 FOR SHARE",
                      "PrivacyContext(u,tenant,actor,account,member,session,factor)",
                      "Unprotect(envelope,purpose)","Protect(plain,purpose)","rows.Take(ReviewPageSize)",
                      'r with {Operation="privacy/review/inspect",Fields=fields}',
                      "SealReviewCursor(Bytes(rows[ReviewPageSize-1]"):
        need(invariant in queue,"review queue invariant missing "+invariant)
    need("SELECT *" not in queue and "protected_detail" not in queue and "INSERT INTO" not in queue and
         "UPDATE " not in queue and "DELETE FROM" not in queue,"queue may only discover assigned metadata")
    need(cycle_executable(queue_index).strip()=="CREATE INDEX ix_c06_pra_reviewer_queue ON c06_privacy_review_authority\n (tenant_id,reviewer_account_id,reviewer_membership_id,request_id,revision);" and
         cycle_executable(queue_down).strip()=="DROP INDEX ix_c06_pra_reviewer_queue ON c06_privacy_review_authority;",
         "queue index may not change history, permissions or unrelated schema")
    for invariant in ('r.Operation=="privacy/review/inspect"',
                      "SELECT factor_id,factor_revision FROM c05_identity_mfa_factor",
                      "Enum.GetValues<C06PrivacyReviewOutcome>()","ledger.CanPrepareAsync(candidate,ct)",
                      "new C06PrivacyReviewInspection(scope.RequestId"):
        need(invariant in review_flow,"inspection must use current exact domain and metadata "+invariant)
    for invariant in ("two pages return three distinct eligible assignments, omit withdrawn policy",
                      "cursor cannot move to another session of same actor","cursor cannot move to another reviewer",
                      "same-tenant unassigned reviewer denied","browser catalog requires CSRF",
                      "catalog and inspection never create confirmation or evaluate",
                      "independent reviewer sees exact attestation","second exact browser receipt is not disposition"):
        need(invariant in review_mfa_test,"review HTTP runtime oracle missing "+invariant)
    need("review queue index exact order" in review_mfa_fixture and "review queue index reversible" in review_mfa_fixture,
         "review queue schema oracle missing")
    review_client=(ROOT/"frontend/src/app/identity/privacy-review-client.model.ts").read_text(encoding="utf-8")
    review_ui=(ROOT/"frontend/src/app/pages/privacy-review.component.ts").read_text(encoding="utf-8")
    review_template=(ROOT/"frontend/src/app/pages/privacy-review.component.html").read_text(encoding="utf-8")
    review_css=(ROOT/"frontend/src/app/pages/privacy-review.component.css").read_text(encoding="utf-8")
    review_spec=(ROOT/"frontend/tests/c06-privacy-review.spec.ts").read_text(encoding="utf-8")
    for invariant in ("Object.keys(r).length!==keys.length","BigInt(v)<=limit","r['items'].length>3",
                      "x.requestId.toLowerCase()","BigInt(intent.expectedRevision)+1n",
                      "r['outcome']!==intent.outcome","r['disposition']!=='pending'"):
        need(invariant in review_client,"closed review client contract missing "+invariant)
    for invariant in ("privacyReviewCatalog('start')","page.items.length>0||page.nextCursor!==null",
                      "this.context===this.identity.delegationContext()","++this.generation",
                      "privacyReviewInspect(row.requestId)","current.requestId.toLowerCase()!==row.requestId.toLowerCase()",
                      "privacyReviewPrepare(intent)","privacyReviewConfirm(intent,proof.challenge,code)",
                      "this.intent=null;this.challenge.set(null)","form.reset()","clearTimeout(this.expiryTimer)",
                      "this.destroyed=true;this.reset()","this.receipt.set(null);this.status.set('error')"):
        need(invariant in review_ui,"review UI state/authorization guard missing "+invariant)
    for forbidden in ("localStorage","sessionStorage","innerHTML","bypassSecurityTrust","document.cookie"):
        need(forbidden not in review_ui and forbidden not in review_template and forbidden not in review_client,
             "review UI may not retain/inject private values")
    need("@if (available())" in review_template and "La disposición de datos sigue pendiente." in review_template and
         'autocomplete="one-time-code"' in review_template and "Consultar alcance revisado" in review_template and
         "<textarea" not in review_template and "<select" not in review_template,
         "review UI must not choose legal findings or bypass MFA")
    need(":host{display:none;}" in review_css and "grid-column:1 / -1" in review_css and
         "var(--cs-color-action)" in review_css and "var(--cs-hit-target)" in review_css,
         "review UI layout must preserve institutional tokens and absent host")
    for invariant in ("width:320,height:720","width:390,height:844","width:768,height:1024","width:1024,height:768",
                      "width:1440,height:900","new AxeBuilder({page})","inside(field)&&inside(button)&&button.height>=43",
                      "no reviewer surface for","revoked inspection clears previous queue",
                      "clears proof without automatic retry","expired review challenge is removed",
                      "canceled MFA cleared","9007199254740993","toBeFocused()",
                      "delayed catalog cannot restore a discarded page"):
        need(invariant in review_spec,"review browser oracle missing "+invariant)
    need('OperationFeedbackComponent' in review_ui and '@if (error(); as message)' in review_template and
         '<cs-operation-feedback kind="error" [text]="message"' in review_template and
         '[error]="error()"' not in review_template,
         "review expiry and denials must use single operation-local feedback")
    feedback_ui=(ROOT/"frontend/src/app/ui/feedback/operation-feedback.component.ts").read_text(encoding="utf-8")
    feedback_template=(ROOT/"frontend/src/app/ui/feedback/operation-feedback.component.html").read_text(encoding="utf-8")
    need("readonly errorGuidance = input('')" in feedback_ui and
         "errorGuidance() || (context()" in feedback_template and
         "errorGuidance=\"No uses códigos de recuperación para esta verificación. Si continúa el problema, contacta al responsable de seguridad.\"" in review_template and
         "No uses códigos de recuperación para esta verificación. Si continúa el problema, contacta al responsable de seguridad." in review_spec and
         "utiliza una opción de recuperación disponible/)).toHaveCount(0)" in review_spec and
         all(p in workflow for p in ["frontend/src/app/ui/feedback/operation-feedback.component.ts","frontend/src/app/ui/feedback/operation-feedback.component.html"]),
         "privacy denial guidance must match TOTP-only verification without changing unrelated defaults")

    need("unclippedPrepare(page)" in review_spec and "await expect(expired).toHaveCount(1)" in review_spec and
         "Fecha y versiones verificadas" in review_template and
         review_template.index("Preparar verificación")<review_template.index("Fecha y versiones verificadas"),
         "review initial action and expiry must be tested without hiding exact scope")
    need("tests/c06-privacy-review.spec.ts" in workflow,"review Chromium gate missing")
    for invariant in ("readonly pageNumber=signal(1)","readonly pageSummary=computed(",
                      "const count=this.items().length","cursor!==this.cursor()",
                      "if(moveFocus)this.heading()?.nativeElement.focus({preventScroll:false});",
                      "this.pageNumber.set(targetPage)"):
        need(invariant in review_ui,"review pagination focus or scope missing "+invariant)
    load_ui=review_ui.split("async load(cursor='start',moveFocus=false)",1)[1].split("date(value:",1)[0]
    need(load_ui.index("if(moveFocus)")<load_ui.index("this.items.set([])") and
         load_ui.index("if(!this.current(g))return;")<load_ui.index("this.pageNumber.set(targetPage)") and
         'privacyReviewPrepare(' not in load_ui and 'privacyNoticePrepare(' not in load_ui,
         "catalog navigation cannot restore stale page or create a write")
    need('aria-live="polite" aria-atomic="true">{{ pageSummary() }}' in review_template and
         'load(next,true)' in review_template and "load('start',true)" in review_template and
         'Volver al inicio' in review_template and 'grid-template-columns:minmax(0,1fr) auto' in review_css,
         "catalog pagination accessible controls and stable card layout required")
    for invariant in ("notice pagination keyboard focus and compact cards","Página 1 · 3 avisos disponibles",
                      "Página 2 · 1 aviso disponible","Página 2 · 1 evaluación disponible",
                      "resolver-page1-three-cards-","resolver-page2-keyboard-",
                      "review-page2-390","await expect(heading).toBeFocused()",
                      "await restart.focus();await page.keyboard.press('Enter')","expect(writes).toHaveLength(0)"):
        need(invariant in review_spec,"missing catalog keyboard oracle "+invariant)
    abac_sql=(ROOT/"database/tests/c06_04_abac_mysql.sh").read_text(encoding="utf-8")
    abac_denials=re.findall(r'^reject ".*" ".*" (\d+) "([^"]+)"$',abac_sql,re.M)
    need(len(abac_denials)==22 and {code for code,_ in abac_denials}=={"1452","3819","1062","1644"},
         "ABAC negative oracle must prove exact MySQL rejection causes")
    need(abac_sql.count("mysql --protocol=TCP -h127.0.0.1 -uroot")==3 and
         'SELECT VERSION() LIKE' in abac_sql and 'grep -qx 1' in abac_sql and
         'if [[ "$code" != "$3" || "$matched" != 1 ]]; then' in abac_sql and
         'if [[ -n "$cause" && "$error" == *"$cause"* ]]; then matched=1; fi' in abac_sql and
         [cause for _,cause in abac_denials if "|" in cause]==["ck_c06_case_state|ck_c06_case_revocation"],
         "ABAC readiness or rejection cause oracle missing")
    import json
    def load_catalog(path):
        return json.loads((ROOT/path).read_text(encoding="utf-8"))
    norm=load_catalog("docs/c06/C06_01_CATALOGO_ACCIONES.json")
    role_matrix=load_catalog("docs/c06/C06_02_MATRIZ_ROLES_CAPACIDADES.json")
    overlay_paths=["docs/c06/C06_06_CATALOGO_ACTIVACION.json",
                   "docs/c06/C06_11_CATALOGO_DELEGACION_V3.json",
                   "docs/c06/C06_11_CATALOGO_PRIVACIDAD_V1.json",
                   "docs/c06/C06_11_CATALOGO_REVISION_PRIVACIDAD_V1.json"]
    overlays=[load_catalog(path) for path in overlay_paths]
    activated=[a for overlay in overlays for a in overlay["activated_normative"]]
    need(activated==["platform.breakglass.open","platform.breakglass.read","platform.breakglass.close"],
         "normative activation expanded beyond approved local exception")
    expected_norm={row["action_id"]:row for row in norm["normative_actions"] if row["action_id"] not in activated}
    roles={row["action_id"]:row for row in role_matrix["actions"] if row["source"]=="future_normative"}
    deps=load_catalog("docs/c06/C06_11_DEPENDENCIAS_NORMATIVAS_V1.json")
    need(deps["authority"]=="DOCUMENTATION_ONLY_NOT_RUNTIME_AUTHORIZATION" and deps["schema_version"]==1 and
         deps["classification_status"]=="technical_proposal_not_chapter_activation_or_scope_waiver" and
         deps["source_sha"]=="fc9bf30b19311ce3754e344ac1cedafd17ed0e98" and
         deps["activated_local_exception_actions"]==activated and deps["remaining_normative_actions"]==25 and
         deps["c06_obligations_still_open"]==7 and len(deps["actions"])==25 and len(expected_norm)==25,
         "normative dependency manifest header drift")
    need(set(deps["source_blobs"])==set(overlay_paths+["docs/c06/C06_01_CATALOGO_ACCIONES.json",
         "docs/c06/C06_02_MATRIZ_ROLES_CAPACIDADES.json","docs/PLAN_37_CAPITULOS.md"]),
         "normative provenance source list changed")
    for path,blob in deps["source_blobs"].items():
        need(git("rev-parse",deps["source_sha"]+":"+path)==blob==git("rev-parse","HEAD:"+path),
             "normative provenance changed "+path)
    seen=set()
    for row in deps["actions"]:
        aid=row["action_id"]
        need(aid not in seen and aid in expected_norm and aid in roles,"missing or duplicate normative action "+aid)
        original=expected_norm[aid]; role=roles[aid]
        current=aid.startswith(("authorization.role.","privacy.subject."))
        need(all(row[k]==original[k] for k in ("module","realm","master_source_locator","minimum_boundary","required_attributes")) and
             row["status"]=="closed_not_activated" and row["normative_route_registered"] is False and
             row["general_grantable"] is False and original["http_registered"] is False and original["grantable"] is False and
             role["grantable"] is False and role["policy_activated"] is False and role["inherited_across_tenants"] is False and
             row["c06_obligation"] is current and (row["proposed_owner_chapter"]=="C06")==current and
             bool(row["reason_not_activated"]) and bool(row["dependency_plan_refs"]),
             "normative action enabled, changed or deferred improperly "+aid)
        chapter=row["proposed_owner_chapter"]
        plan=(ROOT/"docs/PLAN_37_CAPITULOS.md").read_text(encoding="utf-8")
        need(re.search(r"(?m)^"+re.escape(chapter)+r" \|",plan) is not None,"invalid chapter reference "+chapter)
        for locator in row["dependency_plan_refs"]:
            if re.fullmatch(r"C\d\d",locator):
                need(re.search(r"(?m)^"+re.escape(locator)+r" \|",plan) is not None,"unknown chapter "+locator)
            else:
                need(re.fullmatch(r"C\d\d-\d\d",locator) is not None,"invalid plan locator "+locator)
                plan_path=ROOT/"docs/planificacion-futura"/(locator[:3]+"_MICROFASES_PROPUESTAS.md")
                need(plan_path.is_file() and ("| "+locator+" |") in plan_path.read_text(encoding="utf-8"),
                     "unverified proposed dependency "+locator)
        seen.add(aid)
    need(seen==set(expected_norm),"unclassified normative actions")
    # Isolate local evidence variables from the original source audit.
    def verify_local_validation_snapshot(deps):
        # An immutable evidence snapshot, NOT a permission grant or proof for a later SHA.
        # Preserve the seven unresolved general obligations and distinguish their
        # already executed bounded effects from the eighteen future actions.
        snapshot=deps["local_validation_snapshot"]
        need(snapshot["status"]=="bounded_local_effects_verified_not_certification_or_general_activation" and
             re.fullmatch(r"[0-9a-f]{40}",snapshot["head_sha"]) is not None and
             git("merge-base","HEAD",snapshot["head_sha"])==snapshot["head_sha"] and
             type(snapshot["run_id"]) is int and snapshot["run_id"]>0 and
             type(snapshot["job_id"]) is int and snapshot["job_id"]>0,
             "invalid historical local evidence identity")
        group_contract={"delegation":("PASS C06-11 FLOW MYSQL checks=",False),
            "roles":("PASS C06-11 OWNER ROLE FLOW MYSQL checks=",False),
            "ceilings":("PASS C06-11 OWNER CEILING FLOW checks=",False),
            "access":("PASS C06-11 PROFILE ACCESS MFA MYSQL cumulative checks=",True),
            "rectify":("PASS C06-11 RECTIFICATION FLOW MYSQL checks=",False),
            "erase":("PASS C06-11 PHOTO MINIMIZATION FLOW MYSQL checks=",False),
            "object":("PASS C06-11 PHOTO RESTRICTION FLOW MYSQL checks=",False)}
        need(set(snapshot["check_groups"])==set(group_contract),"local evidence group inventory changed")
        for name,(marker,cumulative) in group_contract.items():
            evidence=snapshot["check_groups"][name]
            need(type(evidence["checks"]) is int and evidence["checks"]>0 and
                 evidence["marker"]==marker+str(evidence["checks"])+";" and
                 evidence["cumulative"] is cumulative,"invalid or overlapping local evidence group "+name)
        expected_groups={"authorization.role.assign":["delegation","roles"],
            "authorization.role.delegate":["ceilings","delegation"],
            "authorization.role.revoke":["delegation","roles","ceilings"],
            "privacy.subject.access":["access"],"privacy.subject.rectify":["rectify"],
            "privacy.subject.erase":["erase"],"privacy.subject.object":["object"]}
        expected_routes_by_action={"authorization.role.assign":["owner/roles/confirm","delegation/confirm","delegation/read"],
            "authorization.role.delegate":["owner/ceilings/confirm","delegation/confirm","delegation/read"],
            "authorization.role.revoke":["owner/roles/confirm","owner/ceilings/confirm","delegation/confirm","delegation/read"],
            "privacy.subject.access":["privacy/profile-access/confirm","privacy/profile-access/read"],
            "privacy.subject.rectify":["privacy/profile-rectification/confirm","privacy/profile-rectification/read"],
            "privacy.subject.erase":["privacy/profile-photo-minimization/confirm","privacy/profile-photo-minimization/read"],
            "privacy.subject.object":["privacy/profile-photo-restriction/confirm","privacy/profile-photo-restriction/read"]}
        mapped=set()
        for row in deps["actions"]:
            if not row["c06_obligation"]:
                need("local_validation" not in row,"future action falsely marked validated")
                continue
            aid=row["action_id"]; validation=row["local_validation"]
            need(aid in expected_groups and validation["groups"]==expected_groups[aid] and
                 validation["routes"]==["/api/v1/identity/"+r for r in expected_routes_by_action[aid]] and
                 bool(validation["scope"]) and bool(validation["gap"]) and
                 row["reason_not_activated"]=="bounded_local_effect_validated_general_scope_not_closed",
                 "missing bounded effect or unresolved general scope "+aid)
            known_routes=set()
            for path in validation["catalogs"]:
                blob=snapshot["catalog_blobs"][path]
                need(git("rev-parse",snapshot["head_sha"]+":"+path)==blob==git("rev-parse","HEAD:"+path),
                     "local validation catalog changed without refreshed evidence "+path)
                catalog=load_catalog(path)
                need(catalog["activated_normative"]==[],"local validation cannot confer a general grant")
                known_routes.update(x["http_route"] for x in catalog["actions"])
                mapped.add(path)
            need(set(validation["routes"])<=known_routes,"local evidence route mismatch "+aid)
        need(mapped==set(snapshot["catalog_blobs"]),"unmapped local evidence catalog")
        print("PASS C06-11 historical evidence map: 7 bounded effects; 7 general obligations still open; 18 future actions unchanged")
    verify_local_validation_snapshot(deps)
    expected_routes=[{r["http_route"] for r in norm["api_actions"] if
                      r["source_file"]=="backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"}]+[
                     {r["http_route"] for r in overlay["actions"]} for overlay in overlays]
    # Keep historical dependency provenance intact; the new local overlay grants no normative actions.
    notice_overlay=load_catalog("docs/c06/C06_11_CATALOGO_AVISOS_PRIVACIDAD_V1.json")
    need(notice_overlay["activated_normative"]==[],"notice activated normative permissions")
    expected_routes.append({r["http_route"] for r in notice_overlay["actions"]})
    owner_overlay=load_catalog("docs/c06/C06_11_CATALOGO_ADMIN_PROPIETARIO_V1.json")
    need(owner_overlay["activated_normative"]==[] and owner_overlay["authority"]=="LAB_ONLY_NOT_GRANTABLE" and
         owner_overlay["schema_version"]==1 and len(owner_overlay["actions"])==6,
         "owner administrative transport cannot activate normative actions")
    for family in ("roles","ceilings"):
        commands=("catalog","prepare","confirm")
        expected_group={"/api/v1/identity/owner/"+family+"/"+command for command in commands}
        rows=[row for row in owner_overlay["actions"] if row["family"]==family]
        need(len(rows)==len(commands) and {r["http_route"] for r in rows}==expected_group and
             all(r["method"]=="POST" and r["normative_grantable"] is False and r["requires_verified_owner"] is True and
                 r["requires_mfa"]==(r["http_route"].endswith("/confirm")) and r["default_enabled"] is False and
                 r["writer_flag"]=="CRECISOL_C06_OWNER_"+("ROLE" if family=="roles" else "CEILING")+"_LAB_ENABLED" and
                 r["http_flag"]=="CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED" for r in rows),
             "owner transport metadata drift")
        expected_routes.append(expected_group)
    role_catalog_row=next(r for r in owner_overlay["actions"] if r["http_route"]=="/api/v1/identity/owner/roles/catalog")
    need(role_catalog_row["read_only"] is True and role_catalog_row["maximum_items"]==3 and role_catalog_row["response"]==["items"],
         "owner role discovery must remain bounded and read-only")
    ceiling_catalog_row=next(r for r in owner_overlay["actions"] if r["http_route"]=="/api/v1/identity/owner/ceilings/catalog")
    need(ceiling_catalog_row["read_only"] is True and ceiling_catalog_row["maximum_items"]==8 and
         ceiling_catalog_row["response"]==["items","nextCursor"] and
         ceiling_catalog_row["continuation"]=="ninth_fully_authorized_scope_only" and
         ceiling_catalog_row["cursor"]=="opaque_session_bound_5_minutes",
         "owner ceiling discovery must remain bounded and read-only")
    publication=load_catalog("docs/c06/C06_11_CATALOGO_PUBLICACION_AVISOS_V1.json")
    publication_routes={"/api/v1/identity/privacy/notice/catalog","/api/v1/identity/privacy/notice/inspect","/api/v1/identity/privacy/notice/prepare","/api/v1/identity/privacy/notice/confirm"}
    need(publication["schema_version"]==1 and publication["authority"]=="LAB_ONLY_NOT_GRANTABLE" and
         publication["scope"]=="structured_notice_publication_only" and publication["activated_normative"]==[] and
         publication["default_enabled"] is False and publication["writer_flag"]=="CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED" and
         publication["http_flag"]=="CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED" and
         len(publication["actions"])==4 and {r["http_route"] for r in publication["actions"]}==publication_routes,
         "notice publication authority or inventory drift")
    for row in publication["actions"]:
        confirming=row["operation_code"]=="privacy/notice/confirm"
        inspecting=row["operation_code"]=="privacy/notice/inspect"
        cataloging=row["operation_code"]=="privacy/notice/catalog"
        need(row["operation_code"] in ("privacy/notice/catalog","privacy/notice/inspect","privacy/notice/prepare","privacy/notice/confirm") and
             row["http_route"]=="/api/v1/identity/"+row["operation_code"] and row["method"]=="POST" and
             row["requires_independent_resolver"] is True and row["requires_fresh_mfa"]==confirming and
             row["normative_grantable"] is False and row["cache_control"]=="no-store, private" and row["denied_payload"]=="empty" and
             row["required_fields"]==(["cursor"] if cataloging else ["requestId"] if inspecting else ["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision"]+(["challenge","code"] if confirming else [])) and
             row["response_fields"]==(["items","nextCursor"] if cataloging else ["requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","outcome","disposition"] if inspecting else ["requestId","publicationId","revision","status","recordedAtUtc","disposition"] if confirming else ["challenge","expiresAtUtc"]),
             "notice publication metadata drift")
    resolver_catalog=next(row for row in publication["actions"] if row["operation_code"]=="privacy/notice/catalog")
    need(resolver_catalog["page_size"]==3 and resolver_catalog["maximum_candidate_rows"]==32 and
         resolver_catalog["continuation"]=="fourth_fully_authorized_choice_only" and
         resolver_catalog["cursor"]=="opaque_host_session_bound_5_minutes","notice catalog bounded metadata drift")
    expected_routes.append(publication_routes)
    profile_overlay=load_catalog("docs/c06/C06_11_CATALOGO_ACCESO_PERFIL_V1.json")
    profile_routes={"/api/v1/identity/privacy/profile-access/read"}
    need(profile_overlay["schema_version"]==1 and profile_overlay["authority"]=="LAB_ONLY_NOT_GRANTABLE" and
         profile_overlay["default_enabled"] is False and profile_overlay["activated_normative"]==[] and
         profile_overlay["scope"]=="own_current_profile_access_projection_only" and
         profile_overlay["required_flags"]==["CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED",
           "CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_ACCESS_HTTP_LAB_ENABLED"] and
         len(profile_overlay["actions"])==1,"profile HTTP overlay scope drift")
    pr=profile_overlay["actions"][0]
    need(pr["http_route"] in profile_routes and pr["operation_code"]=="privacy/profile-access/read" and pr["method"]=="POST" and
         pr["required_fields"]==["requestId"] and pr["response_fields"]==["requestId","publicationId","revision",
          "recordedAtUtc","displayName","language","timeZone","photoPngBase64","disposition"] and
         pr["normative_grantable"] is False and pr["read_only"] is True and pr["cache_control"]=="no-store, private" and
         pr["denied_payload"]=="empty","profile HTTP overlay projection drift")
    expected_routes.append(profile_routes)
    profile_resolver=load_catalog("docs/c06/C06_11_CATALOGO_RESOLUTOR_PERFIL_V1.json")
    resolver_commands=("catalog","inspect","prepare","confirm")
    resolver_routes={"/api/v1/identity/privacy/profile-access/"+cmd for cmd in resolver_commands}
    need(profile_resolver["authority"]=="LAB_ONLY_NOT_GRANTABLE" and profile_resolver["schema_version"]==1 and
         profile_resolver["scope"]=="independent_profile_access_resolver_only" and profile_resolver["default_enabled"] is False and
         profile_resolver["activated_normative"]==[] and profile_resolver["required_flags"]==["CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_RESOLVER_HTTP_LAB_ENABLED"] and
         profile_resolver["page_size"]==3 and profile_resolver["maximum_candidate_rows"]==32 and
         len(profile_resolver["actions"])==4 and {row["http_route"] for row in profile_resolver["actions"]}==resolver_routes,
         "profile resolver scope drift")
    for row in profile_resolver["actions"]:
        need(row["operation_code"] in ["privacy/profile-access/"+cmd for cmd in resolver_commands] and
             row["http_route"]=="/api/v1/identity/"+row["operation_code"] and row["method"]=="POST" and
             row["requires_independent_resolver"] is True and row["requires_fresh_mfa"]==row["operation_code"].endswith("/confirm") and
             row["normative_grantable"] is False and row["denied_payload"]=="empty" and row["cache_control"]=="no-store, private",
             "profile resolver transport drift")
    expected_routes.append(resolver_routes)
    rectification_overlay=load_catalog("docs/c06/C06_11_CATALOGO_RECTIFICACION_PERFIL_V1.json")
    rectification_commands=("catalog","inspect","prepare","confirm","read")
    rectification_resolver_routes={"/api/v1/identity/privacy/profile-rectification/"+cmd for cmd in rectification_commands[:-1]}
    rectification_receipt_routes={"/api/v1/identity/privacy/profile-rectification/read"}
    need(rectification_overlay["schema_version"]==1 and rectification_overlay["authority"]=="LAB_ONLY_NOT_GRANTABLE" and
         rectification_overlay["scope"]=="independent_exact_profile_rectification_only" and
         rectification_overlay["default_enabled"] is False and rectification_overlay["activated_normative"]==[] and
         rectification_overlay["required_server_keys"] is True and rectification_overlay["page_size"]==3 and
         rectification_overlay["maximum_candidate_rows"]==32 and len(rectification_overlay["actions"])==5 and
         rectification_overlay["required_flags"]==["CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED"] and
         {r["http_route"] for r in rectification_overlay["actions"]}==rectification_resolver_routes|rectification_receipt_routes,
         "rectification HTTP isolated overlay drift")
    for row in rectification_overlay["actions"]:
        cmd=row["operation_code"].split("/")[-1]
        need(row["operation_code"]=="privacy/profile-rectification/"+cmd and cmd in rectification_commands and
             row["http_route"]=="/api/v1/identity/"+row["operation_code"] and row["method"]=="POST" and
             row["required_http_flag"]==("CRECISOL_C06_PRIVACY_RECTIFICATION_RECEIPT_HTTP_LAB_ENABLED" if cmd=="read" else "CRECISOL_C06_PRIVACY_RECTIFICATION_RESOLVER_HTTP_LAB_ENABLED") and
             row["requires_independent_resolver"]==(cmd!="read") and row["requires_subject"]==(cmd=="read") and
             row["requires_fresh_mfa"]==(cmd=="confirm") and row["normative_grantable"] is False and
             row["cache_control"]=="no-store, private" and row["denied_payload"]=="empty",
             "rectification HTTP operation drift")
        if cmd in ("read","confirm"):
            need(row["response_fields"]==["requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"],
                 "rectification HTTP receipt must discriminate category effect")
    expected_routes.extend([rectification_resolver_routes,rectification_receipt_routes])
    photo_overlay=load_catalog("docs/c06/C06_11_CATALOGO_SUPRESION_FOTO_V1.json")
    photo_commands=("catalog","inspect","prepare","confirm","read")
    photo_resolver_routes={"/api/v1/identity/privacy/profile-photo-minimization/"+cmd for cmd in photo_commands[:-1]}
    photo_receipt_routes={"/api/v1/identity/privacy/profile-photo-minimization/read"}
    need(photo_overlay["schema_version"]==1 and photo_overlay["authority"]=="LAB_ONLY_NOT_GRANTABLE" and
         photo_overlay["scope"]=="independent_exact_optional_photo_minimization_only" and photo_overlay["default_enabled"] is False and
         photo_overlay["activated_normative"]==[] and photo_overlay["required_server_keys"] is True and
         photo_overlay["page_size"]==3 and photo_overlay["maximum_candidate_rows"]==32 and
         photo_overlay["required_flags"]==["CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","CRECISOL_C06_PRIVACY_PROFILE_PHOTO_MINIMIZATION_LAB_ENABLED"] and
         len(photo_overlay["actions"])==5 and {r["http_route"] for r in photo_overlay["actions"]}==photo_resolver_routes|photo_receipt_routes,
         "photo minimization independent transport inventory drift")
    for row in photo_overlay["actions"]:
        cmd=row["operation_code"].split("/")[-1]
        need(cmd in photo_commands and row["operation_code"]=="privacy/profile-photo-minimization/"+cmd and
             row["http_route"]=="/api/v1/identity/"+row["operation_code"] and row["method"]=="POST" and
             row["required_http_flag"]==("CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RECEIPT_HTTP_LAB_ENABLED" if cmd=="read" else "CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RESOLVER_HTTP_LAB_ENABLED") and
             row["requires_independent_resolver"]==(cmd!="read") and row["requires_subject"]==(cmd=="read") and
             row["requires_fresh_mfa"]==(cmd=="confirm") and row["normative_grantable"] is False and
             row["cache_control"]=="no-store, private" and row["denied_payload"]=="empty","photo minimization operation scope drift")
        if cmd in ("read","confirm"):
            need(row["response_fields"]==["requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"],
                 "photo minimization typed receipt shape drift")
    expected_routes.extend([photo_resolver_routes,photo_receipt_routes])
    need([len(group) for group in expected_routes]==[75,4,5,3,4,1,3,3,4,1,4,4,1,4,1] and
         len(set().union(*expected_routes))==117,"reviewed identity route inventory collision")
    wire_fixture=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/DelegationWireFixture.cs").read_text(encoding="utf-8")
    for label,expected_group in zip(("Baseline","Exception","Delegation","Intake","Review","Notice","OwnerRole","OwnerCeiling","NoticeWrite","ProfileAccess","ProfileResolver","RectificationResolver","RectificationReceipt","PhotoMinimizationResolver","PhotoMinimizationReceipt"),expected_routes):
        matches=re.findall(r"private static readonly string\[\] "+label+r"Routes\s*=\s*\[([\s\S]*?)\];",wire_fixture)
        need(len(matches)==1,"missing route oracle "+label)
        routes=re.findall(r'"([^"]+)"',matches[0])
        need(len(routes)==len(expected_group) and set(routes)==expected_group,"route oracle drift "+label)
    need("((IEndpointRouteBuilder)app).DataSources.SelectMany" in wire_fixture and
         "actual.SetEquals(expected)" in wire_fixture and "VerifyRouteInventory(app);" in wire_fixture and
         'methods.HttpMethods.SequenceEqual(new[]{"POST"},StringComparer.Ordinal)' in wire_fixture,
         "actual Kestrel route comparison not wired")
    print("PASS C06-11 normative source classification 25/25; seven current C06 obligations preserved; actual route checks require E2")
    def verify_identity_member_source():
        schema=(ROOT/"database/migrations/051_c06_identity_membership_access_source.sql").read_text(encoding="utf-8")
        reversal=(ROOT/"database/migrations/051_c06_identity_membership_access_source.down.sql").read_text(encoding="utf-8")
        reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06IdentityMembershipAccessSource.cs").read_text(encoding="utf-8")
        fixture=(ROOT/"database/tests/c06_11_identity_membership_access_source_fixture.sh").read_text(encoding="utf-8")
        need(all(s in schema for s in ("q.category_code='identity'","q.right_code='access'",
            "m.membership_id=q.membership_id","a.security_revision=NEW.account_revision",
            "m.approval_revision=NEW.membership_revision","trg_c06_pimt_no_update",
            "trg_c06_pimt_no_delete","n.revision>t.revision")) and
            not re.search(r"(?im)^\s*(GRANT|ALTER TABLE|INSERT INTO)\s",schema) and
            "history must be preserved" in reversal,
            "identity membership source must remain exact, immutable and non-authorizing")
        need(all(s in reader for s in ("IsolationLevel.Serializable","FOR SHARE","t.handler_id=@handler",
            "CryptographicOperations.FixedTimeEquals","s.subject_account_id=@subject",
            "n.revision>t.revision","not_authorization")) and all(s not in reader for s in
            ("password_phc","mailbox_ciphertext","token_hmac","SELECT *")),
            "identity membership projection must remain bounded and fail-closed")
        need("identity_member_test current" in fixture and "identity_member_test stale" in fixture and
            "populated reversal denied" in fixture and
            'source "$ROOT/database/tests/c06_11_identity_membership_access_source_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8") and
            all(s in workflow for s in ["database/migrations/051_c06_identity_membership_access_source.sql","database/migrations/051_c06_identity_membership_access_source.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06IdentityMembershipAccessSource.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/IdentityMembershipAccessSourceFixture.cs","database/tests/c06_11_identity_membership_access_source_fixture.sh"]),
            "identity membership source MySQL harness missing")
        need('<Compile Include="../../src/Crecisol.Infrastructure/Authorization/MySqlC06IdentityMembershipAccessSource.cs" Link="MySqlC06IdentityMembershipAccessSource.cs" />' in
            (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8"),
            "identity membership fixture must compile the exact internal source without exposing it")
    verify_identity_member_source()
    def verify_identity_access_publication():
        old_sql=(ROOT/"database/migrations/049_c06_profile_photo_restriction_execution.sql").read_text(encoding="utf-8")
        up_sql=(ROOT/"database/migrations/052_c06_identity_membership_access_publication.sql").read_text(encoding="utf-8")
        down_sql=(ROOT/"database/migrations/052_c06_identity_membership_access_publication.down.sql").read_text(encoding="utf-8")
        branch="       OR (p.effect_code=2 AND au.effect_code=2 AND t.outcome_code=4 AND q.right_code='access' AND q.category_code='identity'\n         AND p.handler_id=UNHEX('7F060011B10140008000000000000001') AND p.handler_revision=1\n         AND EXISTS(SELECT 1 FROM c06_privacy_resolution_target rt\n           JOIN c06_privacy_identity_member_target im ON im.tenant_id=rt.tenant_id AND im.request_id=rt.request_id\n             AND im.target_revision=rt.revision AND im.target_id=rt.target_id AND im.verification_ref=rt.verification_ref\n           JOIN c05_identity_membership sm ON sm.tenant_id=im.tenant_id AND sm.membership_id=im.membership_id\n             AND sm.account_id=im.subject_account_id\n           JOIN c05_identity_account sa ON sa.account_id=im.subject_account_id\n           WHERE rt.tenant_id=q.tenant_id AND rt.request_id=q.request_id AND rt.revision=p.target_revision\n             AND rt.target_id=p.target_id AND rt.handler_id=p.handler_id AND rt.handler_revision=p.handler_revision\n             AND rt.subject_account_id=q.account_id AND im.subject_account_id=q.account_id AND im.membership_id=q.membership_id\n             AND rt.withdrawn_at_utc IS NULL AND rt.protected_records_excluded=1 AND im.key_version=1\n             AND rt.verified_at_utc<=im.recorded_at_utc AND im.recorded_at_utc<=UTC_TIMESTAMP(6)\n             AND sa.account_state=1 AND sa.mailbox_verified_at_utc IS NOT NULL AND sa.security_revision=im.account_revision\n             AND sm.membership_state=1 AND sm.approval_revision=im.membership_revision\n             AND sm.granted_at_utc<=UTC_TIMESTAMP(6) AND sm.expires_at_utc>UTC_TIMESTAMP(6)\n             AND NOT EXISTS(SELECT 1 FROM c06_privacy_resolution_target newer_target WHERE newer_target.tenant_id=rt.tenant_id\n               AND newer_target.request_id=rt.request_id AND newer_target.revision>rt.revision)))\n"
        for name in ["trg_c06_pnc_insert","trg_c06_pnc_consume","trg_c06_pne_insert"]:
            pattern=r"CREATE TRIGGER "+name+r"\b[\s\S]*?END\$\$"
            previous=re.findall(pattern,old_sql)
            current=re.findall(pattern,up_sql)
            restored=re.findall(pattern,down_sql)
            need(len(previous)==len(current)==len(restored)==1 and restored==previous and
                current[0].count(branch)==1 and current[0].replace(branch,"")==previous[0],
                "052 must preserve exact historical publication guards "+name)
        need("history must be preserved" in down_sql and
            down_sql.index("CALL c06_identity_access_publication_assert_empty()")<down_sql.index("DROP TRIGGER") and
            not re.search(r"(?im)^\s*(GRANT|REVOKE|ALTER TABLE|DELETE FROM)\s",up_sql),
            "052 cannot expand privileges or discard evidence")
        reader=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyIdentityMembershipAccess.cs").read_text(encoding="utf-8")
        transition=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyNotice.cs").read_text(encoding="utf-8")
        test=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs").read_text(encoding="utf-8")
        harness=(ROOT/"database/tests/c06_11_identity_membership_access_flow_fixture.sh").read_text(encoding="utf-8")
        need(all(x in reader for x in ("s.subject_account_id=@subject","n.subject_account_id=@a",
            "c.consumed_at_utc=n.recorded_at_utc","ReadLockedAsync(scope,target,verification,1,tokenKey,now,ct)",
            "C06IdentityMembershipAccessProjection","q.category_code='identity'")) and
            all(x in transition for x in ("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED","c06-privacy-identity-membership-access-challenge",
            "ReadExactIdentityMembershipTarget","C06IdentityMembershipAccessPublication")),
            "identity access must remain independently gated and exact")
        need(all(x in test for x in ("identity membership genuine resolver MFA receipt only",
            "identity membership rollback preserves MFA and publication","identity membership own exact authorized metadata",
            "identity membership withdrawn recipient denied","identity membership cannot use profile handler")) and
            "identity access reversal preserves publication" in harness and
            'source "$ROOT/database/tests/c06_11_identity_membership_access_flow_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8"),
            "052 requires genuine isolated flow and rollback oracles")
    verify_identity_access_publication()
    def verify_identity_access_http():
        overlay=load_catalog("docs/c06/C06_11_CATALOGO_ACCESO_IDENTIDAD_V1.json")
        contract=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyIdentityMembershipAccessHttpContract.cs").read_text(encoding="utf-8")
        wire=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/DelegationWireFixture.cs").read_text(encoding="utf-8")
        fixture=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs").read_text(encoding="utf-8")
        commands=("catalog","inspect","prepare","confirm","read")
        prefix="privacy/identity-membership-access/"
        rows=overlay["actions"]
        need(overlay["authority"]=="LAB_ONLY_NOT_GRANTABLE" and overlay["activated_normative"]==[] and
            overlay["default_enabled"] is False and overlay["required_schema_version"]==52 and
            overlay["required_flags"]==["CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED","CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED"] and
            len(rows)==5 and {r["operation_code"] for r in rows}=={prefix+c for c in commands},
            "identity membership isolated HTTP catalogue drift")
        for row in rows:
            command=row["operation_code"].split("/")[-1]
            need(row["http_route"]=="/api/v1/identity/"+prefix+command and row["method"]=="POST" and
                row["requires_independent_resolver"]==(command!="read") and row["requires_subject"]==(command=="read") and
                row["requires_fresh_mfa"]==(command=="confirm") and row["normative_grantable"] is False and
                row["required_http_flag"]==("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_READ_HTTP_LAB_ENABLED" if command=="read" else "CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_RESOLVER_HTTP_LAB_ENABLED") and
                row["cache_control"]=="no-store, private" and row["denied_payload"]=="empty",
                "identity membership operation contract drift")
            need(row["response_fields"]=={"catalog":["items","nextCursor"],"inspect":["requestId","right","category","submittedAtUtc","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","outcome","disposition"],"prepare":["challenge","expiresAtUtc"],"confirm":["requestId","publicationId","revision","recordedAtUtc","status","disposition","effect"],"read":["requestId","publicationId","revision","recordedAtUtc","roleCode","profileKind","grantedAtUtc","expiresAtUtc","changedAtUtc","accountCreatedAtUtc","mailboxVerifiedAtUtc","disposition","effect"]}[command] and
                row["required_fields"]=={"catalog":["cursor"],"inspect":["requestId"],"prepare":["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision"],"read":["requestId"],"confirm":["requestId","expectedRevision","planRevision","recipientRevision","authorityRevision","attestationRevision","challenge","code"]}[command],"identity membership HTTP fields drift")
        for label,expected in (("IdentityMembershipResolver",commands[:-1]),("IdentityMembershipRead",commands[-1:])):
            matches=re.findall(r"private static readonly string\[\] "+label+r"Routes\s*=\s*\[([\s\S]*?)\];",wire)
            need(len(matches)==1 and set(re.findall(r'"([^"]+)"',matches[0]))=={"/api/v1/identity/"+prefix+c for c in expected},
                "identity membership Kestrel route inventory drift")
        need(all(x in contract for x in ("CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_ACCESS_LAB_ENABLED","CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_RESOLVER_HTTP_LAB_ENABLED","CRECISOL_C06_PRIVACY_IDENTITY_MEMBERSHIP_READ_HTTP_LAB_ENABLED",
                'row.Category!="identity"',"C06IdentityMembershipAccessPublication","C06IdentityMembershipAccessProjection",
                "ValidPublication","data.RoleCode","data.MailboxVerifiedAtUtc",'effect="identity-membership-access"')) and
            all(x not in contract for x in ("C06ProfileAccessProjection","C06ProfileAccessPublication","protected_profile","password_phc","mailbox_ciphertext")) and
            "C06PrivacyIdentityMembershipAccessHttpContract.EnabledFor(operation)" in transport and
            transport.index("C06PrivacyIdentityMembershipAccessHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync(") and
            "C06PrivacyIdentityMembershipAccessHttpContract.TryApply(operation, fields, result, out var membershipSafe)" in transport,
            "identity membership HTTP exact closed projection and flags required")
        need(all(x in fixture for x in ("identity membership HTTP default off","identity membership resolver flag cannot map read",
            "identity membership read flag cannot map resolver","identity membership HTTP subject exact bounded metadata",
            "identity membership HTTP resolver exact receipt no data",'MembershipHttpDeny("read",own,HttpStatusCode.Unauthorized,3)')) and
            all(x in workflow for x in ("backend/src/Crecisol.Api/Contracts/C06PrivacyIdentityMembershipAccessHttpContract.cs","docs/c06/C06_11_CATALOGO_ACCESO_IDENTIDAD_V1.json")),
            "identity membership real HTTP evidence path required")
    verify_identity_access_http()
    def verify_identity_membership_subject_ui():
        model=(ROOT/"frontend/src/app/identity/privacy-notice-client.model.ts").read_text(encoding="utf-8")
        api=(ROOT/"frontend/src/app/identity/identity-api.service.ts").read_text(encoding="utf-8")
        portal=(ROOT/"frontend/src/app/pages/privacy-requests.component.ts").read_text(encoding="utf-8")
        template=(ROOT/"frontend/src/app/pages/privacy-requests.component.html").read_text(encoding="utf-8")
        browser=(ROOT/"frontend/tests/c06-privacy-requests.spec.ts").read_text(encoding="utf-8")
        need(all(x in model for x in ("decodePrivacyIdentityMembershipAccess","decodeIdentityMembershipCandidate",
            "r['effect']!=='identity-membership-access'","r['category']!=='identity'","futureUtc(r['expiresAtUtc'])")) and
            all(x in portal for x in ("++this.membershipEpoch","epoch===this.membershipEpoch","this.clearMembership();",
                "context===this.identity.delegationContext()","document.visibilityState==='visible'",
                "item.right==='access'&&item.category==='identity'","this.identity.privacyIdentityMembershipRead(requestId)")) and
            "privacyDecisionPost('identity-membership-access','read',{requestId})" in api and
            "toggleMembership(item.requestId)" in template and "ni cierran tu solicitud" in template and
            all(x not in portal+template+model for x in ("localStorage","sessionStorage","innerHTML","indexedDB")) and
            all(x in browser for x in ("C06 subject membership access responsive",
                "C06 membership denied or malformed response is neutral","C06 membership access decoder rejects")),
            "membership subject exact decoder, cleanup, protected view and browser oracles required")
    verify_identity_membership_subject_ui()
    need('privacyMembershipRoleLabel' in (ROOT/'frontend/src/app/identity/privacy-notice-client.model.ts').read_text(encoding='utf-8'), 'membership presentation labels required')
    independence=(ROOT/'database/migrations/054_c06_privacy_independent_authority.sql').read_text(encoding='utf-8')
    need(all(x in independence for x in ('BEFORE INSERT ON c06_privacy_resolution_authority','e.tenant_id=NEW.tenant_id','e.request_id=NEW.request_id','e.authority_id=NEW.authority_id','SIGNAL SQLSTATE')), 'independent resolver SQL registration guard required')
    def verify_identity_membership_resolver_ui():
        api=(ROOT/"frontend/src/app/identity/identity-api.service.ts").read_text(encoding="utf-8")
        review=(ROOT/"frontend/src/app/pages/privacy-review.component.ts").read_text(encoding="utf-8")
        template=(ROOT/"frontend/src/app/pages/privacy-review.component.html").read_text(encoding="utf-8")
        workspace=(ROOT/"frontend/src/app/pages/identity-workspace.component.html").read_text(encoding="utf-8")
        browser=(ROOT/"frontend/tests/c06-privacy-review.spec.ts").read_text(encoding="utf-8")
        need(all("privacyDecisionPost('identity-membership-access','"+op+"'," in api for op in ("catalog","inspect","prepare","confirm")) and
            all(x in review for x in ("privacyIdentityMembershipCatalog('start')","privacyIdentityMembershipInspect(row.requestId)",
                "identityMembershipIntent(selected)","privacyIdentityMembershipPrepare(intent)",
                "privacyIdentityMembershipConfirm(intent,proof.challenge,code)","row.category!=='identity'",
                "identity-membership-resolver","this.workflowMode===this.mode()")) and
            '<cs-privacy-identity-membership-resolver mode="membership" />' in workspace and
            "El resolutor no consulta ni modifica los datos de la membresía." in template and
            "Publicar acceso a la membresía no cierra la solicitud." in template and
            all(x in browser for x in ("C06 membership resolver client rejects profile scope",
                "identity-membership-resolver-catalog-","identity-membership-resolver-inspect-",
                "identity-membership-resolver-mfa-","identity-membership-resolver-denied-",
                "identity-membership-resolver-receipt-details-")),
            "membership resolver shared protected UI and five-resolution browser evidence required")
    verify_identity_membership_resolver_ui()
    # Resolution is a domain-only successor. Preserve the review policy's
    # exact behavior and all actual historical route/ledger checks.
    prior_review=git("show","abb18efc41213e212f7bab893c08b29285f5ba69:backend/src/Crecisol.Domain/Authorization/C06PrivacyRequestPolicy.cs")
    for old,new in (("private static bool LiveAuthority(","internal static bool LiveAuthority("),
                    ("private static C06PrivacyReviewOutcome? Outcome(","internal static C06PrivacyReviewOutcome? Outcome(")):
        need(prior_review.count(old)==1,"review helper baseline drift")
        prior_review=prior_review.replace(old,new)
    # Only the explicit strengthened review independence rules may differ.
    for old,new in (("if(previous.Command!=C06PrivacyReviewCommand.Assess||previous.Reviewer==a.Reviewer||","if(previous.Command!=C06PrivacyReviewCommand.Assess||previous.Reviewer==a.Reviewer||\n                   previous.ReviewerMembershipId==a.MembershipId||previous.AuthorityId==a.AuthorityId||"),
                    ("!prior.MayAssess||prior.Reviewer!=previous.Reviewer||","!prior.MayAssess||prior.Reviewer!=previous.Reviewer||\n                   previous.RecordedAtUtc<prior.FromUtc||previous.RecordedAtUtc>=prior.UntilUtc||")):
        need(prior_review.count(old)==1,"review independence baseline drift")
        prior_review=prior_review.replace(old,new)
    need(prior_review.strip()==assessment.strip(),"review domain behavior changed beyond explicit strengthening")
    resolution=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06PrivacyResolutionPolicy.cs").read_text(encoding="utf-8")
    resolution_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/PrivacyResolutionContracts.cs").read_text(encoding="utf-8")
    resolution_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Program.cs").read_text(encoding="utf-8")
    for invariant in ("t.Command!=C06PrivacyReviewCommand.Attest","t.PreviousEventId!=a.EventId",
                      "C06PrivacyAssessmentPolicy.Outcome(b,now)!=t.Outcome",
                      "C06PrivacyAssessmentPolicy.LiveAuthority(a,s,now)","auth.Actor==s.Subject",
                      "auth.Actor==a.Reviewer||auth.Actor==t.Reviewer","auth.Scope!=s",
                      "plan.Attestation!=i.Attestation","recipient.Scope!=s","recipient.CurrentVerified",
                      "target.Scope!=s","target.VerifiedAtUtc!=now","target.ProtectedRecordsExcluded",
                      "b.Hold!=C06PrivacyHold.Clear","i.ExpectedResolutionRevision==long.MaxValue",
                      "previous.Intent.Attestation.Revision>=t.Revision","Advances(newTarget,oldTarget)",
                      "proof.Intent==i","proof.SessionId==e.SessionId","proof.ConsumedAtUtc==now",
                      "x.Intent!=i","!x.SubjectPublicationVerified","!x.ProtectedRecordsPreserved",
                      "notice&&(x.CategoryEffectVerified||x.CategoryExecutionId is not null)",
                      "!notice&&(!x.CategoryEffectVerified||x.CategoryExecutionId is null",
                      "checked(i.ExpectedResolutionRevision+1)","not_legal_fulfilment"):
        need(invariant in resolution,"privacy resolution policy invariant missing "+invariant)
    for forbidden in ("MySqlConnector","Microsoft.AspNetCore","HttpClient","System.IO","System.Net",
                      "Environment.GetEnvironmentVariable","public static bool Allows"):
        need(forbidden not in resolution,"resolution domain dependency or grant drift "+forbidden)
    for invariant in ('new[]{"access","rectify","erase","object"}','new[]{"profile","identity","security","case-records"}',
                      "Enum.GetValues<C06PrivacyReviewOutcome>()","C06PrivacyAssessmentPolicy.Decide",
                      "same attestation replay","old data snapshot cannot be executed again",
                      "old plan cannot be reused","unverified publication","notice never accepts destructive receipt",
                      "legal hold added","cross tenant target","recipient substitution","old publication cannot be replayed"):
        need(invariant in resolution_tests,"resolution contract oracle missing "+invariant)
    need("PrivacyResolutionContracts.Run(Check,review,attesting);" in resolution_runner and
         "PrivacyResolutionContracts.cs" in workflow and "C06PrivacyResolutionPolicy.cs" in workflow,
         "resolution domain contracts not wired into the real .NET gate")
    photo_minimization=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoMinimizationPolicy.cs").read_text(encoding="utf-8")
    for invariant in ('i.Scope.Right!="erase"','i.Scope.Category!="profile"',
                      "C06PrivacyResolutionEffect.CategoryMinimization","C06PrivacyResolutionPolicy.CanPrepare(evidence)",
                      "C06PrivacyResolutionPolicy.CanExecute(evidence)","evidence.Proof is not null",
                      "source.PlanApprovalEvidenceId!=evidence.Plan.ApprovalEvidenceId",
                      "source.TargetVerificationEvidenceId!=target.VerificationEvidenceId",
                      "source.ApprovedBefore!=lockedBefore","lockedBefore.PhotoState!=2",
                      "PhotoState=0,PhotoCommitment=null,UpdatedAtUtc=evidence.NowUtc",
                      "observedAfter==expected.After","not_a_receipt"):
        need(invariant in photo_minimization,"photo minimization boundary missing "+invariant)
    for forbidden in ("MySqlConnector","Microsoft.AspNetCore","HttpClient","System.IO","System.Net","Environment.GetEnvironmentVariable"):
        need(forbidden not in photo_minimization,"photo minimization domain dependency drift "+forbidden)
    for invariant in ("photo minimization exact independent source prepares","photo minimization preserves exact profile commitment",
                      "photo minimization exact readback matches","photo minimization denies ",
                      "active hold","unelapsed retention","cross effect","cross category","invalid or no-op approved snapshot",
                      "photo minimization rejects partial or substituted readback","photo minimization redacts references and commitments"):
        need(invariant in resolution_tests,"photo minimization contract oracle missing "+invariant)
    need("backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoMinimizationPolicy.cs" in workflow,"photo minimization gate missing")
    photo_restriction=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoRestrictionPolicy.cs").read_text(encoding="utf-8")
    need("backend/src/Crecisol.Domain/Authorization/C06ProfilePhotoRestrictionPolicy.cs" in workflow and
         "photo restriction exact readback" in resolution_tests and
         "photo restriction unknown purpose denied" in resolution_tests and
         "photo restriction preserves retained data under hold" in resolution_tests and
         "photo restriction unavailable state denies" in resolution_tests and
         'DenyRestriction(restriction,restrictionSource,restrictionAfter,"replay already restricted")' in resolution_tests,
         "photo restriction domain gate or negative evidence missing")
    for invariant in ('i.Scope.Right!="object"','i.Scope.Category!="profile"',
                      'C06PrivacyResolutionEffect.ProcessingRestriction',
                      'C06PrivacyResolutionPolicy.CanExecute(evidence)',
                      'source.ApprovedBefore!=locked.State','source.PurposeRuleId!=evidence.Policy.PurposeRuleId',
                      'source.PurposeEvidenceId!=evidence.Basis.PurposeEvidenceId','locked!.State.Revision==0'):
        need(invariant in photo_restriction,"photo restriction scope invariant missing: "+invariant)

    rectification=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06ProfileRectificationPolicy.cs").read_text(encoding="utf-8")
    for invariant in ("C06PrivacyResolutionPolicy.CanExecute(evidence)","C06PrivacyResolutionPolicy.CanPrepare(evidence)",
                      'i.Scope.Right!="rectify"','i.Scope.Category!="profile"',
                      "source.Target!=target.Version","source.PlanApprovalEvidenceId!=evidence.Plan.ApprovalEvidenceId",
                      "source.TargetVerificationEvidenceId!=target.VerificationEvidenceId",
                      "source.ApprovedBefore!=lockedBefore","lockedBefore.UpdatedAtUtc>=evidence.NowUtc",
                      "basis.Hold!=C06PrivacyHold.Clear","PrivateDisplayName.Parse(value)",
                      "DisplayName=name.Value,UpdatedAtUtc=evidence.NowUtc",
                      "observedAfter==expected.After","not_a_receipt"):
        need(invariant in rectification,"rectification exact source/handler invariant missing "+invariant)
    for forbidden in ("MySqlConnector","Microsoft.AspNetCore","HttpClient","System.IO","System.Net",
                      "Environment.GetEnvironmentVariable"):
        need(forbidden not in rectification,"rectification domain dependency drift "+forbidden)
    for invariant in ("rectification exact independently verified display name prepares",
                      "rectification changes exactly display name and timestamp",
                      "rectification exact readback matches approved effect",
                      "active hold requires a preservation handler","stale or substituted exact profile snapshot",
                      "unsafe, noncanonical or no-op replacement","rectification denies partial or substituted readback",
                      "rectification logs redact profile and identifiers"):
        need(invariant in resolution_tests,"rectification contract oracle missing "+invariant)
    need("backend/src/Crecisol.Domain/Authorization/C06ProfileRectificationPolicy.cs" in workflow,"rectification gate missing")
    for invariant in ("C06ProfileRectificationPreference : byte", "source.PreferencePatch",
                      'source.ReplacementDisplayName!=""', "ValidPreferencePatch(patch)",
                      "TimeZoneInfo.TryFindSystemTimeZoneById", "Language=patch.Value", "TimeZone=patch.Value"):
        need(invariant in rectification,"rectification preference policy missing "+invariant)
    for invariant in ("rectification preference exact independently approved field",
                      "rectification preference rejects extra field", "rectification preference missing MFA denied",
                      "rectification preference mixed payload denied", "rectification preference hold denied",
                      "rectification preference invalid field value or no-op denied",
                      "rectification preference v2 authorized roundtrip", "rectification preference envelope tamper denied"):
        need(invariant in resolution_tests,"rectification preference oracle missing "+invariant)
    preference_up=(ROOT/"database/migrations/057_c06_profile_rectification_preferences.sql").read_text(encoding="utf-8")
    preference_down=(ROOT/"database/migrations/057_c06_profile_rectification_preferences.down.sql").read_text(encoding="utf-8")
    # 057 must change exactly one CHECK on the isolated replacement table.
    # Unlike the blanket no-ALTER rule for new ledgers, this narrow allowlist
    # validates the complete executable SQL, including the binary literals.
    def preference_migration_exact(source, expected):
        return " ".join(re.sub(r"(?m)^\s*--[^\n]*$", "", source).split()) == expected
    preference_table="ALTER TABLE c06_privacy_profile_rectification_replacement "
    preference_up_exact=(preference_table+"DROP CHECK ck_c06_prreplace_envelope, "
        "ADD CONSTRAINT ck_c06_prreplace_envelope_v2 CHECK(OCTET_LENGTH(replacement_envelope)=285 "
        "AND SUBSTRING(replacement_envelope,1,1) IN (X'01',X'02'));")
    preference_down_exact=(preference_table+"DROP CHECK ck_c06_prreplace_envelope_v2, "
        "ADD CONSTRAINT ck_c06_prreplace_envelope CHECK(OCTET_LENGTH(replacement_envelope)=285 "
        "AND SUBSTRING(replacement_envelope,1,1)=X'01');")
    need(preference_migration_exact(preference_up,preference_up_exact) and
         preference_migration_exact(preference_down,preference_down_exact),
         "preference envelope migration must preserve v1 and require exact version")
    for mutation in (
        preference_up.replace("285","286"),
        preference_up.replace("X'01',X'02'","X'01',X'02',X'03'"),
        preference_up.replace("c06_privacy_profile_rectification_replacement","c05_identity_account"),
        preference_up+"\nGRANT SELECT ON sample TO sample_role;",
        preference_up+"\nDELETE FROM c06_privacy_profile_rectification_replacement;",
        preference_up+"\nALTER TABLE c05_identity_account ADD COLUMN unsafe INT;",
        preference_up.replace("DROP CHECK ck_c06_prreplace_envelope,","DROP CHECK ck_c06_prreplace_envelope, DROP COLUMN replacement_envelope,"),
    ):
        need(not preference_migration_exact(mutation,preference_up_exact),"unsafe preference migration mutation accepted")
    need(not preference_migration_exact(preference_down.replace("=X'01'","IN (X'01',X'02')"),preference_down_exact),
         "incompatible preference downgrade mutation accepted")
    print("PASS C06-11 preference CHECK-only DDL and 8 unsafe mutations denied")
    need("database/migrations/057_c06_profile_rectification_preferences.sql" in workflow and "database/migrations/057_c06_profile_rectification_preferences.down.sql" in workflow,"preference migration workflow coverage missing")
    photo_commitment=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationCommitment.cs").read_text(encoding="utf-8")
    for invariant in ('"CRECISOL/C06/profile-photo-minimization/profile/v1"u8',
                      '"CRECISOL/C06/profile-photo-minimization/photo/v1"u8',
                      '"CRECISOL/C06/profile-photo-minimization/source/v1"u8',
                      '"CRECISOL/C06/profile-photo-minimization/confirmation-intent/v1"u8',
                      "source.ApprovedBefore!=lockedSnapshot","CryptographicOperations.FixedTimeEquals(actual,storedSourceMac)",
                      "CryptographicOperations.FixedTimeEquals(intentKey,sourceKey)",
                      "CryptographicOperations.ZeroMemory(stream.GetBuffer())","C06ProfilePhotoMinimizationPolicy.PlanAfterMfa"):
        need(invariant in photo_commitment,"photo minimization commitment missing "+invariant)
    for invariant in ("photo minimization independent canonical content HMAC vectors",
                      "photo minimization independent canonical source HMAC vector",
                      "photo minimization unchanged profile HMAC across photo removal",
                      "photo minimization changed encrypted profile denied","photo minimization changed photo bytes denied",
                      "photo minimization intent stable before and after consumed MFA",
                      "photo minimization intent rejects reused key foreign MFA or active hold"):
        need(invariant in resolution_tests,"photo minimization commitment oracle missing "+invariant)
    need("backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationCommitment.cs" in workflow and
         'Link="C06ProfilePhotoMinimizationCommitment.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8"),
         "photo minimization commitment exact code must run in contract gate")
    photo_source=(ROOT/"database/migrations/046_c06_profile_photo_minimization_source.sql").read_text(encoding="utf-8")
    photo_down=(ROOT/"database/migrations/046_c06_profile_photo_minimization_source.down.sql").read_text(encoding="utf-8")
    photo_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationSources.cs").read_text(encoding="utf-8")
    photo_fixture=(ROOT/"database/tests/c06_11_profile_photo_minimization_source_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("q.right_code='erase'","p.effect_code=4","7F060011A00140008000000000000003",
                      "b.hold_state=1","b.retention_state=1","b.applicability=1","pf.photo_state=2",
                      "profile_commitment<>photo_commitment","trg_c06_ppms_no_update","trg_c06_ppms_no_delete"):
        need(invariant in photo_source,"photo minimization source DDL boundary missing "+invariant)
    need("IF EXISTS(SELECT 1 FROM c06_privacy_profile_photo_minimization_source)" in photo_down and
         "history must be preserved" in photo_down,"photo minimization history rollback boundary")
    for invariant in ("IsolationLevel.Serializable","LIMIT 1 FOR SHARE","q.right_code='erase'","p.effect_code=4",
                      "MatchesSource(sourceKey.Span,source,lockedSnapshot,mac)","C06ProfilePhotoMinimizationPolicy.PlanAfterMfa"):
        need(invariant in photo_reader,"photo minimization source reader boundary missing "+invariant)
    for invariant in ("photo minimization source has no seed","photo minimization empty reversal",
                      "photo minimization cannot reuse rectification source","photo minimization rejected source remains empty",
                      "SHOW GRANTS FOR 'c05_identity_local_runtime'"):
        need(invariant in photo_fixture,"photo minimization SQL oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_profile_photo_minimization_source_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8") and
         "bash -n database/tests/c06_11_profile_photo_minimization_source_fixture.sh" in workflow and all(p in workflow for p in ["database/migrations/046_c06_profile_photo_minimization_source.sql","database/migrations/046_c06_profile_photo_minimization_source.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationSources.cs","database/tests/c06_11_profile_photo_minimization_source_fixture.sh"]),
         "photo minimization source gate missing")
    restriction_ddl=(ROOT/"database/migrations/048_c06_profile_photo_restriction_source.sql").read_text(encoding="utf-8")
    restriction_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionSources.cs").read_text(encoding="utf-8")
    restriction_commitment=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionCommitment.cs").read_text(encoding="utf-8")
    restriction_rollback=(ROOT/"database/migrations/048_c06_profile_photo_restriction_source.down.sql").read_text(encoding="utf-8")
    restriction_fixture=(ROOT/"database/tests/c06_11_profile_photo_restriction_source_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("q.right_code='object'","p.effect_code=5","7F060011A00140008000000000000004",
                      "pol.purpose_rule_ref=NEW.purpose_rule_ref","b.purpose_ref=NEW.purpose_evidence_ref",
                      "b.hold_state IN(1,2)","b.retention_state IN(1,2,3)",
                      "trg_c06_pprs_no_update","trg_c06_pprs_no_delete"):
        need(invariant in restriction_ddl,"photo restriction source DDL boundary missing "+invariant)
    need("history must be preserved" in restriction_rollback and
         "IF EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_source)" in restriction_rollback,"photo restriction source history must survive rollback")
    for invariant in ("IsolationLevel.Serializable","LIMIT 1 FOR SHARE","MatchesCurrentAsync",
                      "C06ProfilePhotoRestrictionCommitment.MatchesSource","C06ProfilePhotoRestrictionPolicy.PlanAfterMfa"):
        need(invariant in restriction_reader,"photo restriction reader boundary missing "+invariant)
    for invariant in ("CRECISOL/C06/profile-photo-restriction/source/v1","CryptographicOperations.FixedTimeEquals",
                      "CryptographicOperations.ZeroMemory(stream.GetBuffer())","w.Write(keyVersion)","w.Write(recordedAtUtc.UtcTicks)"):
        need(invariant in restriction_commitment,"photo restriction commitment boundary missing "+invariant)
    for invariant in ("photo restriction source canonical HMAC vector","photo restriction source substitution denied",
                      "photo restriction source locked-state mismatch denied","photo restriction source zero key denied"):
        need(invariant in resolution_tests,"photo restriction commitment oracle missing "+invariant)
    need('Link="C06ProfilePhotoRestrictionCommitment.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8") and
         all(p in workflow for p in ["backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionCommitment.cs","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionSources.cs","database/migrations/048_c06_profile_photo_restriction_source.sql","database/migrations/048_c06_profile_photo_restriction_source.down.sql","database/tests/c06_11_profile_photo_restriction_source_fixture.sh"]),"photo restriction source test wiring missing")
    need("photo restriction cross-effect witness is real committed minimization" in restriction_fixture and
         "photo restriction rejected source remains empty" in restriction_fixture and
         'source "$ROOT/database/tests/c06_11_profile_photo_restriction_source_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8") and
         "bash -n database/tests/c06_11_profile_photo_restriction_source_fixture.sh" in workflow,"photo restriction MySQL negative gate missing")
    restriction_execution=(ROOT/"database/migrations/049_c06_profile_photo_restriction_execution.sql").read_text(encoding="utf-8")
    restriction_execution_down=(ROOT/"database/migrations/049_c06_profile_photo_restriction_execution.down.sql").read_text(encoding="utf-8")
    restriction_state=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionState.cs").read_text(encoding="utf-8")
    restriction_state_fixture=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/ProfilePhotoRestrictionStateFixture.cs").read_text(encoding="utf-8")
    restriction_execution_fixture=(ROOT/"database/tests/c06_11_profile_photo_restriction_execution_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("PRIMARY KEY(tenant_id,subject_account_id)","restriction_revision=1",
                      "q.right_code='object'","p.effect_code=5","c.consumed_at_utc=NEW.recorded_at_utc",
                      "rs.recorded_at_utc<=c.issued_at_utc","rs.purpose_rule_ref=pol.purpose_rule_ref",
                      "trg_c06_ppre_no_update","trg_c06_ppre_no_delete","p.effect_code IN(2,3,4,5)"):
        need(invariant in restriction_execution,"photo restriction execution DDL invariant missing "+invariant)
    need("WHERE p.effect_code=5" in restriction_execution_down and
         "IF EXISTS(SELECT 1 FROM c06_privacy_profile_photo_restriction_execution)" in restriction_execution_down,
         "photo restriction proof and execution history must survive reversal")
    previous_shared=(ROOT/"database/migrations/047_c06_profile_photo_minimization_execution.sql").read_text(encoding="utf-8").split("-- Extend only the closed effect alternatives; preserve all 045 guards.",1)[1].lstrip()
    current_shared=restriction_execution.split("-- Extend only the closed effect alternatives; preserve all 047 guards.",1)[1].lstrip()
    new_alternatives=re.findall(r"\n       OR \(p\.effect_code=5[\s\S]*?newer_target\.request_id=rt\.request_id AND newer_target\.revision>rt\.revision\)\)\)",current_shared)
    need(len(new_alternatives)==3,"photo restriction must add exactly three closed effect alternatives")
    for alternative in new_alternatives:
        need(not any(x in alternative for x in ("photo_png","protected_profile","profile_updated_at_utc","photo_state")),
             "photo restriction effect must not read or require profile payload")
    restored=current_shared
    for alternative in set(new_alternatives):
        restored=restored.replace(alternative,"")
    need(restored.replace("p.effect_code IN(2,3,4,5)","p.effect_code IN(2,3,4)")==previous_shared and
         restriction_execution_down.split("DROP TABLE c06_privacy_profile_photo_restriction_execution;\n",1)[1]==previous_shared[previous_shared.index("DELIMITER $"):],
         "photo restriction must preserve every earlier proof/publication trigger and restore exact predecessor")
    for invariant in ("IsolationLevel.Serializable","WHERE tenant_id=@t AND account_id=@a FOR SHARE",
                      "WHERE tenant_id=@t AND subject_account_id=@a FOR SHARE",
                      "n.category_execution_id=x.execution_id","c.consumed_at_utc=x.recorded_at_utc",
                      "return new(new(tenant,subject,0,null,null),now)"):
        need(invariant in restriction_state,"photo restriction locked state invariant missing "+invariant)
    need("catch(" not in restriction_state and "protected_profile" not in restriction_state and "photo_png" not in restriction_state,
         "state lookup errors cannot become absence and no profile bytes are needed")
    for invariant in ("authoritative absence after actual erase is not restriction","nonmember tenant denied rather than absent",
                      "weak isolation denied","database permission failure never becomes absence"):
        need(invariant in restriction_state_fixture,"photo restriction state oracle missing "+invariant)
    need("photo restriction execution cannot reuse actual erase proof" in restriction_execution_fixture and
         "photo restriction execution empty reversal" in restriction_execution_fixture and
         'source "$ROOT/database/tests/c06_11_profile_photo_restriction_execution_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8") and
         'Link="MySqlC06ProfilePhotoRestrictionState.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8") and
         "C06_PROFILE_PHOTO_RESTRICTION_STATE_TESTS" in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8") and
         all(p in workflow for p in ["database/migrations/049_c06_profile_photo_restriction_execution.sql","database/migrations/049_c06_profile_photo_restriction_execution.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionState.cs","backend/tests/Crecisol.C06Delegation.MySqlTests/ProfilePhotoRestrictionStateFixture.cs","database/tests/c06_11_profile_photo_restriction_execution_fixture.sh"]),"photo restriction state real gate missing")
    restriction_terminal=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionTerminal.cs").read_text(encoding="utf-8")
    for invariant in ("CRECISOL/C06/profile-photo-restriction/confirmation-intent/v1",
                      "CryptographicOperations.FixedTimeEquals(intentKey,sourceKey)","w.Write(storedMac)",
                      "w.Write(e.Basis.RetainUntilUtc?.UtcTicks??0L)","G(w,e.Authority.ApprovalEvidenceId)"):
        need(invariant in restriction_commitment,"photo restriction confirmation binding missing "+invariant)
    for invariant in ("ReferenceEquals(db,connection)","ReferenceEquals(tx,transaction)",
                      "CryptographicOperations.ZeroMemory(sourceMac)","IsActiveIn(db,tx)"):
        need(invariant in restriction_reader,"photo restriction authenticated handle boundary missing "+invariant)
    for invariant in ("IsolationLevel.Serializable","ReadLockedAsync","ReadVerifiedAsync","HasConsumedProofAsync",
                      "ps.recorded_at_utc<=c.issued_at_utc","ps.restriction_approval_id=@approval",
                      "CryptographicOperations.FixedTimeEquals(storedIntent,intent.Span)",
                      "c.consumed_at_utc=@now","f.last_accepted_step=c.accepted_step",
                      "INSERT INTO c05_identity_audit","INSERT INTO c06_privacy_profile_photo_restriction_execution",
                      "INSERT INTO c06_privacy_notice_event","C06ProfilePhotoRestrictionPolicy.MatchesApplied",
                      "C06PrivacyResolutionPolicy.Decide","profile-photo-restriction/audit/v1"):
        need(invariant in restriction_terminal,"photo restriction atomic terminal boundary missing "+invariant)
    need(not any(x in restriction_terminal for x in ("photo_png","protected_profile","UPDATE c05_identity_scoped_profile",
           "CommitAsync(","BeginTransactionAsync(")),"photo restriction terminal cannot touch payload or own transaction")
    for invariant in ("photo restriction intent stable before and after consumed MFA",
                      "photo restriction intent foreign MFA denied","photo restriction intent binds independent decision context",
                      "photo restriction intent key reuse denied","photo restriction intent replay denied"):
        need(invariant in resolution_tests,"photo restriction intent oracle missing "+invariant)
    need("terminal missing MFA and evidence cannot stage effect" in restriction_state_fixture and
         "denied terminal leaves ledger empty" in restriction_state_fixture and
         'Link="MySqlC06ProfilePhotoRestrictionTerminal.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8") and
         "backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoRestrictionTerminal.cs" in workflow,"photo restriction terminal negative fixture wiring missing")
    photo_writer=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationWriter.cs").read_text(encoding="utf-8")
    for invariant in ("IsolationLevel.Serializable","WHERE tenant_id=@t AND account_id=@a FOR UPDATE",
                      "MatchesCurrentAsync","ReadVerifiedAsync","FixedTimeEquals(actual,intentHmac.Span)",
                      "HasConsumedProofAsync","ps.recorded_at_utc<=c.issued_at_utc","p.effect_code=4",
                      "LIMIT 1 FOR SHARE","SET photo_state=0,photo_png=NULL,updated_at_utc=@now",
                      "AND updated_at_utc=@oldtime AND protected_profile=@old","AND photo_state=2 AND photo_png=@photo",
                      "FixedTimeEquals(observed.ProtectedProfile,old.ProtectedProfile)",
                      "C06ProfilePhotoMinimizationPolicy.MatchesApplied"):
        need(invariant in photo_writer,"photo minimization writer boundary missing "+invariant)
    need("CommitAsync(" not in photo_writer and "BeginTransaction" not in photo_writer and
         "SET protected_profile" not in photo_writer,"photo minimization writer cannot commit or rewrite protected profile")
    photo_writer_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/ProfileRectificationSourcesFixture.cs").read_text(encoding="utf-8")
    for invariant in ("photo minimization writer weak isolation denied","photo minimization writer missing consumed proof denied"):
        need(invariant in photo_writer_tests,"photo minimization writer oracle missing "+invariant)
    need("photo minimization cross-effect witness is a committed live rectification with photo" in photo_fixture,
         "photo minimization cross-effect negative must use a proven nonempty witness")
    need("backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationWriter.cs" in workflow,"photo minimization writer workflow missing")
    photo_mysql_project=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8")
    need(all(('Link="'+name+'.cs"') in photo_mysql_project for name in ["C06ProfilePhotoMinimizationCommitment","MySqlC06ProfilePhotoMinimizationSources","MySqlC06ProfilePhotoMinimizationWriter"]),
         "photo minimization must execute exact internal infrastructure sources in MySQL tests")
    rectification_binding=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationCommitment.cs").read_text(encoding="utf-8")
    for invariant in ('"CRECISOL/C06/profile-rectification-source/v1"u8',
                      "V(b.Plan);V(b.Target);V(b.Handler);","G(b.ReplacementEvidenceId)",
                      "Blob(profileEnvelope);Blob(photo);Blob(replacementEnvelope);",
                      "CryptographicOperations.FixedTimeEquals(actual,approvedCommitment)",
                      "CryptographicOperations.ZeroMemory(stream.GetBuffer())","key.Length!=32"):
        need(invariant in rectification_binding,"rectification source commitment invariant missing "+invariant)
    for invariant in ("rectification source canonical HMAC vector","rectification source canonical absent-photo HMAC vector",
                      "rectification source exact prior ciphertext","rectification source exact replacement ciphertext",
                      "rectification source exact photo bytes","rectification source dedicated key"):
        need(invariant in resolution_tests,"rectification source commitment oracle missing "+invariant)
    need("backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationCommitment.cs" in workflow and
         'Link="C06ProfileRectificationCommitment.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8"),
         "rectification source commitment must execute its exact infrastructure source")
    rectification_envelope=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationReplacementEnvelope.cs").read_text(encoding="utf-8")
    for invariant in ("CRECISOL/C06/profile-rectification-replacement/v1",
                      "C06ProfileRectificationCommitment.WriteBinding(writer,binding)",
                      "C06ProfileRectificationPolicy.ParseReplacement","new AesGcm(key,TagLength)",
                      "RandomNumberGenerator.Fill","PlainLength=256","envelope.Length!=EnvelopeLength",
                      "CryptographicOperations.ZeroMemory(plain)","keyVersion"):
        need(invariant in rectification_envelope,"rectification authenticated replacement invariant missing "+invariant)
    for invariant in ("rectification replacement independent AES-GCM vector",
                      "rectification replacement fixed size and random nonce",
                      "rectification replacement foreign or stale AAD denied",
                      "rectification replacement altered envelope denied",
                      "rectification replacement new nonce cannot replace approved envelope"):
        need(invariant in resolution_tests,"rectification replacement oracle missing "+invariant)
    need("backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationReplacementEnvelope.cs" in workflow and
         'Link="C06ProfileRectificationReplacementEnvelope.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8"),
         "rectification authenticated replacement must execute exact source")



    resolution_source=(ROOT/"database/migrations/032_c06_privacy_resolution_evidence.sql").read_text(encoding="utf-8")
    resolution_down=(ROOT/"database/migrations/032_c06_privacy_resolution_evidence.down.sql").read_text(encoding="utf-8")
    resolution_fixture=(ROOT/"database/tests/c06_11_privacy_resolution_sources_fixture.sh").read_text(encoding="utf-8")
    source_tables={"c06_privacy_resolution_"+name for name in ("recipient","target","plan","authority")}
    source_exec=cycle_executable(resolution_source)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",source_exec,re.I))==source_tables and
         no_authority_change(source_exec),"resolution sources must not add runtime authority")
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(resolution_down),re.I))==source_tables and
         resolution_down.index("CALL c06_privacy_resolution_sources_assert_empty()")<resolution_down.index("DROP TABLE"),
         "resolution reversal must preserve populated history")
    for table in source_tables:
        need("IF EXISTS(SELECT 1 FROM "+table+")" in resolution_down or
             "OR EXISTS(SELECT 1 FROM "+table+")" in resolution_down,"source rollback guard missing "+table)
        for event in ("INSERT","UPDATE","DELETE"):
            need(len(re.findall(r"BEFORE "+event+" ON "+table+r" FOR EACH ROW",source_exec))==1,
                 "source immutable transition guard missing "+table+" "+event)
    for invariant in ("tp.event_revision=t.revision AND tp.event_id=t.event_id",
                      "ap.event_revision=a.revision AND ap.event_id=a.event_id",
                      "a.reviewer_account_id<>t.reviewer_account_id","a.reviewer_membership_id<>t.reviewer_membership_id",
                      "q.account_id=NEW.subject_account_id","q.account_id<>NEW.resolver_account_id",
                      "NEW.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)",
                      "NEW.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)",
                      "m.approval_revision=NEW.membership_revision","ac.security_revision=NEW.account_revision",
                      "np.revision>p.revision","nb.revision>b.revision","ne.revision>t.revision",
                      "nr.revision>r.revision","nx.revision>x.revision",
                      "b.hold_state=2 OR b.retention_state=3","b.retain_until_utc>UTC_TIMESTAMP(6)",
                      "NEW.effect_code=CASE","x.handler_revision=NEW.handler_revision",
                      "protected_records_excluded=1"):
        need(invariant in source_exec,"resolution source integrity missing "+invariant)
    for forbidden in ("protected_detail","mailbox_ciphertext","password_phc","category_execution_id","response_publication_id"):
        need(forbidden not in source_exec,"resolution source contains private content or fictitious execution "+forbidden)
    need(re.search(r"\b(?:UPDATE|DELETE\s+FROM)\s+(?:c05_|c06_privacy_request\b|c06_privacy_review_)",source_exec,re.I) is None,
         "resolution sources may not mutate intake, review or product data")
    for invariant in ("structural review without real provenance","recipient other subject","target other subject",
                      "plan handler version substitution","rectification cannot become minimization",
                      "subject cannot resolve own request","assessor cannot resolve","attester cannot resolve",
                      "foreign resolver membership","plan stale target snapshot",
                      "withdrawal of newest plan cannot restore older plan","recipient replacement rollback",
                      "existing runtime may read resolution sources","source fixture preserves only actual review MFA",
                      "no resolution source performs disposition","no resolution source erases records"):
        need(invariant in resolution_fixture,"resolution source SQL oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_privacy_resolution_sources_fixture.sh"' in review_mfa_fixture and
         "bash -n database/tests/c06_11_privacy_resolution_sources_fixture.sh" in workflow,
         "resolution sources fixture must run after real review MFA")
    source_adapter=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06PrivacyResolutionSources.cs").read_text(encoding="utf-8")
    source_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/PrivacyResolutionSourcesFixture.cs").read_text(encoding="utf-8")
    source_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8")
    source_project=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8")
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable","plan.Scope!=scope",
                      "authority.Scope!=scope","recipient.Scope!=scope","target.Scope!=scope",
                      "target.VerifiedAtUtc!=now","!plan.CurrentApproved","!recipient.CurrentVerified",
                      "account_id=@subject","verification_ref=@verification","approval_ref=@approval",
                      "attestation_id=@attestation","policy_id=@policy","basis_id=@basis","response_template_id=@template",
                      "(handler_id<=>@handler)","(target_id<=>@target)","withdrawn_at_utc IS NULL",
                      "r.revoked_at_utc IS NULL","m.approval_revision=r.membership_revision",
                      "a.security_revision=r.account_revision","Parameters.AddWithValue"):
        need(invariant in source_adapter,"resolution source adapter guard missing "+invariant)
    need(source_adapter.count("ORDER BY revision DESC LIMIT 1 FOR SHARE")==3 and
         source_adapter.count("ORDER BY r.revision DESC LIMIT 1 FOR SHARE")==1 and
         "LIMIT 1 FOR SHARE" in source_adapter,"source latest-version locks missing")
    source_code="\n".join(line for line in source_adapter.splitlines() if not line.strip().startswith("//"))
    need(not re.search(r"\b(?:INSERT\s+INTO|UPDATE\s+\w+|DELETE\s+FROM|GRANT|SELECT\s+\*)\b",source_code,re.I) and
         "protected_detail" not in source_code and "CommitAsync" not in source_code,
         "source adapter cannot mutate data or load private payload")
    for invariant in ("no private request payload","no mutation privilege","no recipient address disclosure",
                      "weak isolation denied","current exact metadata matches","forged plan approval reference",
                      "forged recipient verification","forged target verification","foreign tenant exact IDs denied",
                      "other subject denied","old source versions cannot revive","withdrawn latest plan and revoked authority deny"):
        need(invariant in source_tests,"resolution source comparison test missing "+invariant)
    need("await PrivacyResolutionSourcesFixture.Run();" in source_runner and
         "MySqlC06PrivacyResolutionSources.cs" in source_project and
         "run_resolution_sources current" in resolution_fixture and "run_resolution_sources withdrawn" in resolution_fixture,
         "source comparison must execute real MySQL with isolated SELECT principal")
    for invariant in ("resolver requires current verified recipient","resolver requires current target snapshot",
                      "structural review chain otherwise valid","no fabricated review provenance"):
        need(invariant in resolution_fixture,"resolution evidence independent oracle missing "+invariant)
    notice_sql=(ROOT/"database/migrations/033_c06_privacy_notice.sql").read_text(encoding="utf-8")
    notice_down=(ROOT/"database/migrations/033_c06_privacy_notice.down.sql").read_text(encoding="utf-8")
    notice_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyNotice.cs").read_text(encoding="utf-8")
    notice_fixture=(ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8")
    notice_test=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/PrivacyNoticeFixture.cs").read_text(encoding="utf-8")
    notice_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/Program.cs").read_text(encoding="utf-8")
    notice_tables={"c06_privacy_notice_confirmation","c06_privacy_notice_event"}
    notice_exec=cycle_executable(notice_sql)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",notice_exec,re.I))==notice_tables and
         no_authority_change(notice_exec),"notice migration may not expand runtime grants")
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(notice_down),re.I))==notice_tables and
         notice_down.index("CALL c06_privacy_notice_assert_empty()")<notice_down.index("DROP TABLE"),
         "notice reversal must preserve populated history")
    for table in notice_tables:
        need("EXISTS(SELECT 1 FROM "+table+")" in notice_down,"notice reversal guard missing "+table)
        for event in ("INSERT","UPDATE","DELETE"):
            need(len(re.findall(r"BEFORE "+event+" ON "+table+r" FOR EACH ROW",notice_exec))==1,
                 "notice immutable transition guard missing "+table+" "+event)
    for invariant in ("p.effect_code=1 AND au.effect_code=1","p.handler_id IS NULL AND p.target_id IS NULL",
                      "tp.event_revision=t.revision AND tp.event_id=t.event_id","ap.event_revision=a.revision AND ap.event_id=a.event_id",
                      "au.resolver_account_id NOT IN(a.reviewer_account_id,t.reviewer_account_id)",
                      "au.resolver_membership_id NOT IN(a.reviewer_membership_id,t.reviewer_membership_id)",
                      "rp.subject_account_id=q.account_id","q.account_id=NEW.subject_account_id",
                      "np.revision>p.revision","nrp.revision>rp.revision","nau.revision>au.revision",
                      "ne.revision>t.revision","nb.revision>b.revision","npol.revision>pol.revision",
                      "b.hold_state=2 OR b.retention_state=3","live_factor.last_accepted_step=c.accepted_step",
                      "c.consumed_at_utc=NEW.recorded_at_utc","c.expected_revision=NEW.revision-1",
                      "prev.attestation_revision<t.revision AND pc.plan_revision<p.revision",
                      "uq_c06_pne_confirmation","uq_c06_pne_attestation","uq_c06_pnc_factor_step"):
        need(invariant in notice_exec,"notice SQL guard missing "+invariant)
    need(not re.search(r"\b(?:UPDATE|DELETE\s+FROM)\s+(?:c05_|c06_privacy_request\b|c06_privacy_review_|c06_privacy_resolution_)",notice_exec,re.I) and
         "protected_detail" not in notice_exec and "category_execution_id" not in notice_exec,
         "notice schema cannot execute category effects")
    for invariant in ("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED",'r.Host.EndsWith(".example.test",StringComparison.Ordinal)',
                      "r.Fields.Count!=names.Length+(confirming?2:0)","q.account_id<>@a",
                      "au.effect_code=@effect AND au.revoked_at_utc IS NULL","ledger.ReadLatestAsync(scope,ct)",
                      "ledger.ReadExactAsync(scope,t.Revision-1,t.PreviousEventId,ct)","foreach(var e in new[]{a,t})",
                      "c.intent_hmac=ev.intent_hmac AND c.consumed_at_utc=ev.recorded_at_utc",
                      "C06PrivacyResolutionPolicy.CanPrepare(evidence)","PrivacyResolutionSources().MatchesCurrentAsync",
                      "CRECISOL/C06/privacy-notice/intent/v1","CRECISOL/C06/privacy-notice/confirmation/v1",
                      "CryptographicOperations.FixedTimeEquals","AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false)",
                      "UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step",
                      "C06PrivacyResolutionPolicy.CanExecute(proved)","INSERT INTO c06_privacy_notice_event",
                      "var stored=await LoadPreviousNotice(u,i.Scope)","stored!=decision",
                      "n.subject_account_id=@a","newer.revision>rp.revision","rp.withdrawn_at_utc IS NULL"):
        need(invariant in notice_flow,"notice flow security guard missing "+invariant)
    evidence_loader=notice_flow.split("private async Task<C06LockedPrivacyResolutionEvidence?> LoadNoticeEvidence",1)[1].split("if(receipt is null||u.VerifiedHost is null)return null;",1)[0]
    for invariant in ("au.effect_code=@effect AND au.revoked_at_utc IS NULL",
                      '("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1)',
                      "if((profileAccess?1:0)+(rectification?1:0)+(minimization?1:0)+(restriction?1:0)>1)return null;",
                      "au.revision=(SELECT latest.revision", "au.valid_from_utc<=UTC_TIMESTAMP(6) AND au.valid_until_utc>UTC_TIMESTAMP(6)"):
        need(invariant in evidence_loader,"notice evidence exact effect, exclusivity or live authority guard missing "+invariant)
    ordered=("FixedTimeEquals","AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false)",
             "UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step",
             "C06PrivacyResolutionPolicy.CanExecute(proved)","INSERT INTO c06_privacy_notice_event","stored!=decision")
    need([notice_flow.index(s) for s in ordered]==sorted(notice_flow.index(s) for s in ordered) and
         "CommitAsync(" not in notice_flow and "UPDATE c06_privacy_request" not in notice_flow and
         "DELETE FROM" not in notice_flow and "protected_detail" not in notice_flow,
         "notice must preserve atomic proof, publication, audit and private content")
    eligible_parts=re.findall(r"JOIN c06_privacy_resolution_plan p ON p\.tenant_id=q\.tenant_id AND p\.request_id=q\.request_id[\s\S]*?AND prev\.recorded_at_utc<=a\.recorded_at_utc\)\)",notice_sql)
    need(len(eligible_parts)==3 and len({re.sub(r"\b(?:NEW|c)\.","BOUND.",part) for part in eligible_parts})==1,
         "notice prepare/consume/publication current-source predicates diverged")
    need("c.consumed_at_utc=n.recorded_at_utc AND c.accepted_step IS NOT NULL" in notice_flow and
         "Notice history provenance inconsistent." in notice_flow and
         "no notice HTTP mapping even with internal flag" in notice_test,
         "notice read/history provenance and real disabled HTTP oracle missing")
    publication_contract=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyNoticeWriteHttpContract.cs").read_text(encoding="utf-8")
    pairs=re.findall(r'\["([^"]+)"\]\s*=\s*\[([^\]]*)\]',publication_contract)
    need({op:re.findall(r'"([^"]+)"',fields) for op,fields in pairs}=={
         row["operation_code"]:row["required_fields"] for row in publication["actions"]} and len(pairs)==4,
         "publication contract fields drift")
    for invariant in ('GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED")=="true"&&',
                      'GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true"',
                      'intent.Count!=names.Length','Guid.TryParseExact(intent["requestId"],"D",out request)',
                      'Revision(intent["expectedRevision"],0,long.MaxValue-1,out expected)',
                      'code.All(char.IsAsciiDigit)','TryValidateIntent(operation,intent,out _,out _)','if(!TryValidateIntent(operation,intent,out var request,out var expected))return false','if(!result.Allowed)return true','p.ExpiresAtUtc>now.AddMinutes(5)',
                      'p.ExpiresAtUtc>until','receipt.RequestId!=request','receipt.Revision!=expected+1',
                      'C06PrivacyNoticeHttpContract.TryApply("privacy/notice/read",intent["requestId"],result,out safe)'):
        need(invariant in publication_contract,"notice publication closed projection missing "+invariant)
    need("JsonSerializer.Serialize" not in publication_contract and "CategoryExecutionId" not in publication_contract and
         "AuthorityEvidenceId" not in publication_contract and
         'if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.Enabled) return Results.NotFound();' in transport and
         'if (noticeWrite && name == "code" && (value.Length != 6 || !value.All(char.IsAsciiDigit)))' in transport and
         'if (noticeWrite && name == "expectedRevision") continue;' in transport and
         'if (noticeWrite && !C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields))' in transport and
         transport.index('!C06PrivacyNoticeWriteHttpContract.IsValidIntent(operation, fields)') <
         transport.index('var result = await flow.ExecuteAsync(') and
         'C06PrivacyNoticeWriteHttpContract.TryApply(operation, fields, result, out var publicationSafe)' in transport and
         'Include("CRECISOL_C06_PRIVACY_NOTICE_WRITE_HTTP_LAB_ENABLED",NoticeWriteRoutes)' in wire_fixture,
         "publication transport gate, exact MFA or minimal response drift")
    need('Include("CRECISOL_C06_PRIVACY_NOTICE_HTTP_LAB_ENABLED",NoticeRoutes)' in wire_fixture and
         'GetEnvironmentVariable("CRECISOL_C06_PRIVACY_NOTICE_LAB_ENABLED")=="true"' in wire_fixture,
         "notice inventory requires both independent flags")
    for invariant in ["HTTP notice flag alone cannot register discovery","notice preparation remains unregistered","notice confirmation remains unregistered","notice HTTP requires authenticated subject","notice HTTP denies resolver","notice HTTP denies same-tenant reviewer","notice HTTP denies foreign tenant","notice HTTP denies unknown request","notice HTTP accepts only requestId","notice HTTP denies subject selector","notice HTTP denies tenant header","notice HTTP denies duplicate requestId","notice HTTP browser requires CSRF","notice HTTP successful private response","notice HTTP exact minimal projection","notice HTTP disabled after registration","notice HTTP withdrawal fails closed"]:
        need(invariant in notice_test,"missing real notice HTTP oracle "+invariant)
    for invariant in ("HTTP publication flag alone cannot register writer",
                      "publication flag cannot register subject discovery","notice publication disabled after registration",
                      "notice HTTP requires authenticated resolver","notice HTTP denies assessor","notice HTTP denies attester",
                      "notice HTTP denies self-resolution","notice HTTP denies foreign host","notice publication browser requires CSRF",
                      "notice publication denies tenant header","notice publication denies subject selector",
                      "notice publication denies category effect selector","notice publication denies duplicate requestId",
                      "publication projection rejects malformed untyped or out-of-session proof",
                      "publication projection rejects wrong request revision effect or receipt type","publication projection strips denied payload",
                      "notice HTTP prepare exact minimal projection","notice publication requires six ASCII digits",
                      "notice HTTP proof bound to exact session","notice HTTP proof bound to exact recipient revision",
                      "publication HTTP accepts canonical eleven-digit stale revision",
                      "publication HTTP accepts maximum incrementable stale revision",
                      "publication HTTP rejects noncanonical or overflowing revision",
                      "publication HTTP rejects empty request reference",
                      "publication HTTP rejects zero source revision",
                      "publication HTTP rejects non-attestation revision",
                      "publication invalid and stale intents preserve proof ledger factor and notice",
                      "actual notice HTTP MFA commits protected structured publication",
                      "notice HTTP confirm exact committed receipt without category fulfilment","notice HTTP committed proof cannot replay"):
        need(invariant in notice_test,"missing real publication oracle "+invariant)
    inspection=notice_flow.split("private async Task<OperationalIdentityResult> C06InspectNotice",1)[1].split("private async Task<OperationalIdentityResult> C06NoticeCatalog",1)[0]
    for invariant in ('r.Fields.Count!=1','q.tenant_id=@t AND q.request_id=@q AND q.account_id<>@a',
                      'au.resolver_account_id=@a AND au.resolver_membership_id=@m',
                      'au.account_revision=@ar AND au.membership_revision=@mr',
                      'au.effect_code=@effect AND au.revoked_at_utc IS NULL',
                      '("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1)',
                      'au.revision=(', 'latest.tenant_id=@t AND latest.request_id=@q AND latest.resolver_account_id=@a',
                      'ORDER BY latest.revision DESC LIMIT 1','ORDER BY rp.revision DESC LIMIT 1',
                      'LoadNoticeEvidence(u,tenant,actor,account,member,session,factor,idle,selection,ct,profileAccess,rectification,minimization,restriction,identityAccess)',
                      'new C06PrivacyNoticeInspection'):
        need(invariant in inspection,"notice inspection current scope guard missing "+invariant)
    need("await u.Run(" not in inspection and "await AcceptTotp(" not in inspection and "NoticeIntentDigest(" not in inspection and
         "protected_secret" not in inspection and "new C06PrivacyNoticeReceipt" not in inspection,
         "notice inspection must not issue proof, consume factor or publish")
    for invariant in ("notice inspection needs both flags","notice inspection disabled after registration",
                      "notice inspection denies anonymous","notice inspection denies assessor","notice inspection denies attester",
                      "notice inspection denies subject","notice inspection denies foreign host","notice inspection denies unknown request",
                      "notice inspection denies revision override","notice inspection requires CSRF",
                      "notice resolver exact authorized inspection","notice inspection exact minimal current metadata",
                      "notice inspection creates no proof consumes no MFA and publishes nothing",
                      "notice inspection projection rejects wrong scope revision outcome or type","await InspectCurrent(2)",
                      "notice inspection denies already published attestation","subject notice flag cannot register resolver inspection"):
        need(invariant in notice_test,"missing exact notice inspection oracle "+invariant)
    need('result.Value is not C06PrivacyNoticeInspection row||row.RequestId!=request' in publication_contract and
         'C06PrivacyRequestPolicy.IsRequest(row.Right,row.Category)' in publication_contract and
         'row.AttestationRevision<=1' in publication_contract and
         'if(outcome is null)return null;' in publication_contract and 'ProjectInspection(row,now)' in publication_contract,
         "notice inspection closed projection drift")
    notice_catalog=notice_flow.split("private async Task<OperationalIdentityResult> C06NoticeCatalog",1)[1].split("private byte[] NoticeIntentDigest",1)[0]
    for invariant in ('r.Fields.Count!=1','c06-notice-catalog/v1:','PrivacyContext(u,tenant,actor,account,member,session,factor)',
                      'TryReviewCursor(cursor,purpose,now,out var last)','maximumCandidates=32',
                      'FORCE INDEX (ix_c06_prh_resolver_queue)',
                      'h.tenant_id=@t AND h.resolver_account_id=@a AND h.resolver_membership_id=@m',
                      'h.account_revision=@ar AND h.membership_revision=@mr',
                      'h.effect_code=@effect AND h.revoked_at_utc IS NULL AND h.request_id>@last',
                      '("effect",restriction?5:minimization?4:rectification?3:profileAccess?2:1)','c06-profile-access-catalog/v1:',
                      'h.valid_from_utc<=@now AND h.valid_until_utc>@now',
                      'ORDER BY h.request_id LIMIT 1 FOR SHARE',
                      'inspected<=maximumCandidates','if(inspected==maximumCandidates)break;',
                      'await C06InspectNotice(u,tenant,actor,account,member,session,factor,idle,',
                      'if(!result.Allowed)continue;','candidate.RequestId!=id',
                      'if(items.Count==C06PrivacyNoticePage.PageSize)',
                      'SealReviewCursor(items[^1].RequestId.ToByteArray(true),purpose,now)',
                      'if(row is null)return new(true,new C06PrivacyNoticePage(items.ToArray(),null));'):
        need(invariant in notice_catalog,"notice catalog guard missing "+invariant)
    seek=notice_catalog.split('NextRequest(byte[] after)=>u.One(',1)[1].split('for(int inspected',1)[0]
    need('FROM c06_privacy_resolution_authority_head h' in seek and
         'FROM c06_privacy_resolution_authority au' not in seek and 'NOT EXISTS' not in seek,
         "notice queue must not consume candidate budget on superseded or revoked history")
    need('au.revision=@rev AND au.account_revision=@ar AND au.membership_revision=@mr' in notice_flow and
         notice_flow.count('ORDER BY latest.revision DESC LIMIT 1')==2,
         "notice inspection and preparation must resolve latest exact actor authority")
    notice_queue_up=(ROOT/"database/migrations/037_c06_privacy_notice_queue_index.sql").read_text(encoding="utf-8")
    notice_queue_down=(ROOT/"database/migrations/037_c06_privacy_notice_queue_index.down.sql").read_text(encoding="utf-8")
    for migration in (notice_queue_up,notice_queue_down):
        executable_head=cycle_executable(migration)
        need(not re.search(r"\b(?:GRANT|REVOKE|TRUNCATE|DELETE\s+FROM|DROP\s+DATABASE|ALTER\s+TABLE|CREATE\s+USER|ALTER\s+USER)\b",executable_head,re.I),
             "notice head migration must not alter sources, privileges or evidence")
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",cycle_executable(notice_queue_up),re.I))=={"c06_privacy_resolution_authority_head"} and
         set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(notice_queue_down),re.I))=={"c06_privacy_resolution_authority_head"} and
         set(re.findall(r"\bCREATE\s+TRIGGER\s+(\w+)",cycle_executable(notice_queue_up),re.I))==
         set(re.findall(r"\bDROP\s+TRIGGER\s+(\w+)",cycle_executable(notice_queue_down),re.I))==
         {"trg_c06_pru_queue_insert","trg_c06_pru_queue_revoke"},
         "notice queue migration may create/remove only reconstructible head and its two triggers")
    for invariant in ("fk_c06_prh_exact","ix_c06_prh_resolver_queue","n.revision>a.revision",
                      "AFTER INSERT ON c06_privacy_resolution_authority","AFTER UPDATE ON c06_privacy_resolution_authority",
                      "AND revision<NEW.revision","AND revision>NEW.revision",
                      "AND revision=NEW.revision AND revoked_at_utc IS NULL"):
        need(invariant in notice_queue_up,"notice latest head source invariant missing "+invariant)
    need(notice_queue_up.count("IF ROW_COUNT()<>1")==2 and
         "DROP TRIGGER" not in notice_queue_up and "INSERT INTO c06_privacy_resolution_authority\n" not in notice_queue_up,
         "notice head transitions must be atomic without modifying original authority evidence")
    for invariant in ("catalog eighty-one authority revisions produce one latest choice without duplicate or lost request",
                      "catalog superseded authority cannot prepare notice despite active old source",
                      "catalog eighty older authorities remain active but cannot revive",
                      "catalog latest revocation hides all eighty active older revisions",
                      "catalog latest revoked authority denies exact inspection"):
        need(invariant in notice_test,"missing authority history oracle "+invariant)
    for invariant in ("EXPLAIN ANALYZE $notice_candidate_sql","exact notice candidate SQL extraction failed",
                      '"t","a","m","ar","mr","last","now","effect"',
                      "candidate effect must be bound","@effect=1;","@effect=2;",
                      "MEASURE C06-11 PROFILE EXACT CANDIDATE PLAN effect=2",
                      "profile candidate is exact scoped category",
                      "MEASURE C06-11 NOTICE EXACT CANDIDATE PLAN historical_revisions=81",
                      "notice index reversal preserves all source revisions","notice index restoration preserves all source revisions",
                      "notice derived head exact populated backfill","notice derived head has no direct writer",
                      "INSERT INTO c06_privacy_resolution_authority_head (tenant_id)",
                      "UPDATE c06_privacy_resolution_authority_head SET revision=2",
                      "DELETE FROM c06_privacy_resolution_authority_head",
                      '${statement%% *} command denied',
                      "notice derived head exact after eighty supersessions and revocations",
                      "notice head collapses eighty-one source revisions","notice head reconstruction exact latest sources",
                      "notice supersession rollback restores previous head","notice concurrent supersession has exactly one source winner",
                      "notice concurrent supersession has exactly one current head","notice revocation rollback restores current source and head",
                      "notice historical revocation never replaces current head","notice projection remains canonical after rollback and concurrent writes",
                      "notice head race creates no publication","notice head race consumes no additional proof"):
        need(invariant in notice_fixture,"missing notice index measurement or reversal "+invariant)
    need(notice_catalog.strip().endswith("return new(false);\n    }") and
         "await u.Run(" not in notice_catalog and "await AcceptTotp(" not in notice_catalog and
         "protected_secret" not in notice_catalog and "new C06PrivacyNoticeReceipt" not in notice_catalog,
         "notice catalog must fail closed at exhaustion and never write")
    for invariant in ("notice catalog needs both flags","notice catalog disabled after registration",
                      "notice catalog denies anonymous","notice catalog denies foreign host","notice catalog requires CSRF",
                      "notice catalog denies arbitrary request filter","notice catalog rejects malformed cursor",
                      "notice catalog rejects unauthenticated opaque cursor","notice catalog private HTTP page",
                      "notice catalog exact count with no unauthorized continuation","notice catalog returns only exact current authorized metadata",
                      "await CatalogCurrent(0,0)","await CatalogCurrent(1,0)","await CatalogCurrent(3,0)",
                      "await CatalogCurrent(2,1,2)","await CatalogCurrent(2,0)",
                      "notice catalog projection rejects excess duplicate invalid or untyped page",
                      "notice catalog projection rejects repeated continuation","subject notice flag cannot register resolver catalog"):
        need(invariant in notice_test,"missing resolver catalog oracle "+invariant)
    need('page.Items.Count>C06PrivacyNoticePage.PageSize' in publication_contract and
         '!seen.Add(item.RequestId)' in publication_contract and
         'ProjectInspection(item,now)' in publication_contract and
         'page.NextCursor==intent["cursor"]' in publication_contract,
         "notice catalog projection must remain bounded, typed and unique")
    notice_read=notice_flow.split("private async Task<OperationalIdentityResult> C06ReadOwnNotice",1)[1].split(
        "private async Task<OperationalIdentityResult> C06NoticeTransition",1)[0]
    for invariant in ('r.Fields.Count is not (1 or 2)','bool latest=r.Fields.Count==1',
                      '!latest&&(!r.Fields.TryGetValue("publicationId"',
                      'n.tenant_id=@t AND n.request_id=@q AND n.subject_account_id=@a',
                      '(@latest=1 OR n.publication_id=@p)','@latest=0 OR NOT EXISTS',
                      'newer_notice.tenant_id=n.tenant_id AND newer_notice.request_id=n.request_id',
                      'newer_notice.revision>n.revision','q.account_id=n.subject_account_id',
                      "q.identity_state='mfa-verified'",'rp.subject_account_id=q.account_id',
                      'c.consumed_at_utc=n.recorded_at_utc AND c.accepted_step IS NOT NULL',
                      'c.outcome_code=n.status_code AND c.expected_revision=n.revision-1',
                      'rp.withdrawn_at_utc IS NULL','newer.revision>rp.revision',
                      'rp.valid_from_utc<=UTC_TIMESTAMP(6) AND rp.valid_until_utc>UTC_TIMESTAMP(6)',
                      'LIMIT 1 FOR SHARE','("latest",latest?1:0)','DbId(Bytes(row,"publication_id"))'):
        need(invariant in notice_read,"own latest notice read guard missing "+invariant)
    need(not re.search(r"\b(?:INSERT|UPDATE|DELETE)\b",notice_read,re.I),
         "notice discovery must not mutate publication or confirmation")
    for invariant in ("notice discovery disabled by default","no discovery before publication",
                      "subject discovers own latest receipt without publication identifier",
                      "resolver cannot discover subject notice","same-tenant reviewer cannot discover subject notice",
                      "cross-tenant discovery denied","invented request discovery denied",
                      "untrusted subject discovery selector denied",
                      "invalid explicit publication cannot fall back to discovery",
                      "empty explicit publication cannot fall back to discovery","withdrawn recipient discovery fails closed"):
        need(invariant in notice_test,"notice discovery real fixture missing "+invariant)

    for invariant in ("actual first review MFA on missing-evidence request","actual independent attestation MFA",
                      "notice disabled by default","foreign host denied","assessor cannot resolve","attester cannot resolve",
                      "subject cannot self-resolve","same actor another session cannot consume","proof cannot replace recipient",
                      "incorrect real TOTP rejected","recipient source actually superseded after MFA preparation",
                      "superseded recipient invalidates pending notice proof","old notice proof cannot bind to new recipient revision",
                      "source replacement denials preserve factor proof notice and audit","older recipient remains active but cannot revive",
                      "late publication failure rolls back MFA, proof, publication and audit",
                      "actual notice MFA commits protected structured publication","notice proof replay denied",
                      "same attestation cannot publish again","only verified subject obtains exact publication receipt",
                      "resolver cannot read subject inbox","withdrawn recipient fails closed"):
        need(invariant in notice_test,"notice real transaction oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_privacy_notice_fixture.sh"' in resolution_fixture and
         "await PrivacyNoticeFixture.Run();" in notice_runner and
         "bash -n database/tests/c06_11_privacy_notice_fixture.sh" in workflow and
         "GRANT INSERT ON crecisol_c05.c06_privacy_notice_event TO 'c06_privacy_notice_test'" in notice_fixture and
         "C06_PRIVACY_NOTICE_ROLLBACK_DSN=" in notice_fixture,
         "notice fixture must execute after source tests and restrict late writer")
    # MySQL names are at most 32 ASCII characters. Verify fixture principals
    # before real CI, including the source adapter name fixed after ERROR 1470.
    principal_names=set(re.findall(r"'(c06_[a-z0-9_]+)'@'%'",resolution_fixture+"\n"+notice_fixture))
    need("c06_privacy_res_source_test" in principal_names and
         "c06_privacy_res_source_test" in source_tests and all(0<len(name)<=32 for name in principal_names),
         "invalid disposable MySQL principal name")
    for invariant in ("catalog genuine MFA intake receipt","catalog genuine independent assessment MFA",
                      "catalog genuine independent attestation MFA","catalog exact real review provenance",
                      "catalog actual fourth authorized choice yields opaque continuation",
                      "catalog real cursor rejects another session of same resolver","catalog real cursor rejects another actor",
                      "catalog real cursor rejects authenticated ciphertext tampering",
                      "catalog real continuation exhaustive without duplicates or foreign choices",
                      "catalog existing cursor rechecks revoked continuation and reveals nothing",
                      "catalog restart excludes revoked choice and has no phantom continuation",
                      "catalog multipage and revocation preserve publication proof factor and audit",
                      'MEASURE C06-11 NOTICE CATALOG eligible=4','await FreshStep(accounts[0],factorIds[0])',
                      'await FreshStep(accounts[1],factorIds[1])'):
        need(invariant in notice_test,"missing genuine multipage catalog oracle "+invariant)
    need('C06_PRIVACY_NOTICE_INTAKE_DSN=' in notice_fixture and
         'User ID=c06_delegation_flow_test' in notice_fixture and
         '"12" "four original plus eight genuine catalog review MFA transitions"' in notice_fixture and
         '"8" "four original plus four genuine catalog requests remain pending"' in notice_fixture,
         "catalog fixture must preserve source/receipt/provenance separation")
    for protected in ("c06_privacy_request_intent","c06_privacy_request","c06_privacy_review_event",
                      "c06_privacy_review_confirmation","c06_privacy_review_provenance","c06_privacy_notice_event",
                      "c06_privacy_notice_confirmation"):
        for grant in re.findall(r"(?i)GRANT\s+([^;]+?)\s+ON\s+crecisol_c05\."+protected+
                                r"\s+TO\s+'c06_delegation_fixture_test'",notice_fixture):
            need(not re.search(r"(?i)\b(INSERT|UPDATE|DELETE|ALL)\b",grant),
                 "catalog fixture must never write protected evidence "+protected)
    # 042 deliberately extends the historical notice chain, never replaces its
    # authorities or its original 033 source. Check exact reversibility and
    # all three persistence gates independently of the new flow fixture.
    rectification_up=(ROOT/"database/migrations/043_c06_profile_rectification_source.sql").read_text(encoding="utf-8")
    rectification_down=(ROOT/"database/migrations/043_c06_profile_rectification_source.down.sql").read_text(encoding="utf-8")
    rectification_fixture=(ROOT/"database/tests/c06_11_profile_rectification_source_fixture.sh").read_text(encoding="utf-8")
    rectification_exec=cycle_executable(rectification_up)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",rectification_exec,re.I))=={"c06_privacy_profile_rectification_source"},
         "rectification source migration scope drift")
    need(no_authority_change(rectification_exec) and
         not re.search(r"\b(?:INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE)\b",rectification_exec,re.I),
         "rectification source must not seed, grant or change data")
    for invariant in ("FOREIGN KEY(tenant_id,request_id,plan_revision,plan_id)",
                      "FOREIGN KEY(tenant_id,request_id,target_revision,target_id)",
                      "FOREIGN KEY(tenant_id,subject_account_id)",
                      "uq_c06_prs_replacement(tenant_id,replacement_evidence_id)",
                      "q.right_code='rectify' AND q.category_code='profile'",
                      "p.effect_code=3","p.approval_ref=NEW.plan_approval_ref",
                      "rt.verification_ref=NEW.target_verification_ref",
                      "pf.updated_at_utc=NEW.profile_updated_at_utc",
                      "ap.event_revision=att.revision AND ap.event_id=att.event_id",
                      "sp.event_revision=ass.revision AND sp.event_id=ass.event_id",
                      "np.revision>p.revision","nt.revision>rt.revision","nb.revision>b.revision",
                      "nr.revision>pol.revision","ne.revision>att.revision",
                      "BEFORE UPDATE ON c06_privacy_profile_rectification_source",
                      "BEFORE DELETE ON c06_privacy_profile_rectification_source"):
        need(invariant in rectification_up,"rectification source invariant missing "+invariant)
    need("replacement_payload" not in rectification_exec and "display_name" not in rectification_exec and
         "protected_profile VARBINARY" not in rectification_exec,
         "rectification source must not duplicate personal payload")
    need(set(re.findall(r"\bDROP\s+TABLE\s+(\w+)",cycle_executable(rectification_down),re.I))=={"c06_privacy_profile_rectification_source"} and
         "C06 rectification source history must be preserved" in rectification_down and
         rectification_down.index("CALL c06_rectification_source_assert_empty()")<rectification_down.index("DROP TABLE"),
         "rectification source reversal must preserve history")
    for invariant in ("rectification source empty reversal","rectification source uses genuine review MFA provenance",
                      "rectification source rollback leaves no row","rectification source exact immutable metadata",
                      "rectification source denies all existing runtime access","rectification source never changes profile",
                      "rectification source never publishes","rectification source never consumes resolution MFA",
                      "rectification populated reversal preserves source"):
        need(invariant in rectification_fixture,"rectification source fixture invariant missing "+invariant)
    need('database/tests/c06_11_profile_rectification_source_fixture.sh' in notice_fixture and
         'database/migrations/043_c06_profile_rectification_source.sql' in workflow and 'database/migrations/043_c06_profile_rectification_source.down.sql' in workflow and 'database/tests/c06_11_profile_rectification_source_fixture.sh' in workflow,
         "rectification source real SQL gate missing")
    rectification_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationSources.cs").read_text(encoding="utf-8")
    rectification_reader_test=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/ProfileRectificationSourcesFixture.cs").read_text(encoding="utf-8")
    for invariant in ("IsolationLevel.Serializable","transaction.Connection!=connection",
                      "q.right_code='rectify' AND q.category_code='profile'",
                      "s.plan_approval_ref=@approval","s.target_verification_ref=@verification",
                      "pf.updated_at_utc=s.profile_updated_at_utc","p.withdrawn_at_utc IS NULL",
                      "np.revision>p.revision","nt.revision>rt.revision","ne.revision>att.revision",
                      "ns.plan_revision>s.plan_revision","LIMIT 1 FOR SHARE","cmd.Parameters.AddWithValue",
                      "keyVersion==CommitmentKeyVersion","C06ProfileRectificationCommitment.Matches"):
        need(invariant in rectification_reader,"rectification reader invariant missing "+invariant)
    rectification_query=rectification_reader.split('"""')[1]
    need(not any(x in rectification_query for x in ("protected_profile","photo_png","protected_detail","mailbox_ciphertext")),
         "rectification metadata reader must not read private payloads")
    for invariant in ("no protected profile payload","no original photo payload","weak isolation denied",
                      "exact independent source commitment","wrong commitment key version","changed prior encrypted row",
                      "changed original photo","changed approved replacement","withdrawn source cannot revive"):
        need(invariant in rectification_reader_test,"rectification reader oracle missing "+invariant)
    for invariant in ("run_rectification_sources current","run_rectification_sources withdrawn",
                      "GRANT SELECT(tenant_id,account_id,updated_at_utc,photo_state)","rect_commit_hex"):
        need(invariant in rectification_fixture,"rectification isolated reader fixture missing "+invariant)
    need('backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationSources.cs' in workflow and 'backend/tests/Crecisol.C06Delegation.MySqlTests/ProfileRectificationSourcesFixture.cs' in workflow and
         'Link="MySqlC06ProfileRectificationSources.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8") and
         "await ProfileRectificationSourcesFixture.Run(rectificationPhase)" in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8"),
         "rectification reader must execute exact infrastructure source")
    replacement_up=(ROOT/"database/migrations/044_c06_profile_rectification_replacement.sql").read_text(encoding="utf-8")
    replacement_down=(ROOT/"database/migrations/044_c06_profile_rectification_replacement.down.sql").read_text(encoding="utf-8")
    replacement_provider=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationReplacementSources.cs").read_text(encoding="utf-8")
    replacement_exec=cycle_executable(replacement_up)
    replacement_trigger_names=set(re.findall(r"\bCREATE\s+TRIGGER\s+(\w+)",replacement_exec,re.I))
    previous_privacy_triggers=set(re.findall(r"\bCREATE\s+TRIGGER\s+(\w+)",
        cycle_executable((ROOT/"database/migrations/032_c06_privacy_resolution_evidence.sql").read_text(encoding="utf-8"))+rectification_exec,re.I))
    need(replacement_trigger_names=={"trg_c06_prreplace_insert","trg_c06_prreplace_no_update","trg_c06_prreplace_no_delete"}
         and replacement_trigger_names.isdisjoint(previous_privacy_triggers),
         "replacement triggers must not collide with recipient/source ledger")
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",replacement_exec,re.I))=={"c06_privacy_profile_rectification_replacement"} and
         no_authority_change(replacement_exec) and
         not re.search(r"\b(?:INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE)\b",replacement_exec,re.I),
         "replacement migration must be isolated and not seed or grant")
    for invariant in ("FOREIGN KEY(tenant_id,request_id,plan_revision)","FOREIGN KEY(tenant_id,replacement_evidence_id)",
                      "replacement_envelope VARBINARY(285)","OCTET_LENGTH(replacement_envelope)=285",
                      "s.replacement_evidence_id=NEW.replacement_evidence_id","pf.updated_at_utc=s.profile_updated_at_utc",
                      "p.withdrawn_at_utc IS NULL","np.revision>p.revision","nt.revision>rt.revision",
                      "BEFORE UPDATE ON c06_privacy_profile_rectification_replacement",
                      "BEFORE DELETE ON c06_privacy_profile_rectification_replacement"):
        need(invariant in replacement_up,"replacement persistence invariant missing "+invariant)
    need("C06 rectification replacement history must be preserved" in replacement_down and
         replacement_down.index("CALL c06_rectification_replacement_assert_empty()")<replacement_down.index("DROP TABLE"),
         "replacement reversal must preserve history")
    for invariant in ("IsolationLevel.Serializable",".ReadExactAsync(scope,plan,target,now,ct)",
                      "s.replacement_evidence_id=r.replacement_evidence_id","r.replacement_evidence_id=@replacement",
                      "LIMIT 1 FOR SHARE","cmd.Parameters.AddWithValue","source.MatchesCiphertexts",
                      "ReferenceEquals(transaction,callerTransaction)","ReferenceEquals(transaction.Connection,connection)",
                      "connection.State==ConnectionState.Open","!IsActiveIn(callerConnection,callerTransaction)",
                      "CryptographicOperations.FixedTimeEquals(commitmentKey,replacementKey)",
                      "C06ProfileRectificationReplacementEnvelope.OpenAuthorized","not_a_grant"):
        need(invariant in replacement_provider,"replacement provider invariant missing "+invariant)
    for invariant in ("C06PrivacyResolutionPolicy.CanExecute(evidence)","C06PrivacyResolutionPolicy.CanPrepare(evidence)",
                      "CanOverwriteWithoutPreservation(evidence.Basis,checkedAtUtc)","intent.Plan!=binding.Plan"):
        need(invariant in rectification_envelope,"replacement authorization invariant missing "+invariant)
    for invariant in ("replacement empty reversal","replacement rollback leaves no payload","replacement exact immutable envelope",
                      "replacement exact distinct triggers installed","replacement reversal removes only its triggers",
                      "replacement exact distinct triggers restored","replacement preserves all prior trigger definitions across apply/down/reapply",
                      "replacement denies all existing principals","run_rectification_replacement missing",
                      "run_rectification_replacement current","run_rectification_replacement withdrawn",
                      "replacement populated reversal preserves envelope"):
        need(invariant in rectification_fixture,"replacement fixture missing "+invariant)
    for invariant in ("metadata principal cannot read replacement envelope","replacement real persisted AES-GCM roundtrip",
                      "replacement verified handle is not authorization","replacement changed profile denied","replacement withdrawn plan denied",
                      "replacement handle bound to active source transaction","replacement handle cannot transfer transaction",
                      "replacement handle invalid after rollback"):
        need(invariant in rectification_reader_test,"replacement provider oracle missing "+invariant)
    for invariant in ("rectification replacement authorized consumed MFA","rectification replacement missing consumed MFA denied",
                      "rectification replacement hold denies overwrite preparation","rectification replacement revoked resolver denied"):
        need(invariant in resolution_tests,"replacement authorization oracle missing "+invariant)
    need('backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationReplacementSources.cs' in workflow and 'database/migrations/044_c06_profile_rectification_replacement.sql' in workflow and 'database/migrations/044_c06_profile_rectification_replacement.down.sql' in workflow and
         'Link="MySqlC06ProfileRectificationReplacementSources.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8"),
         "replacement provider exact source gate missing")
    rectification_codec=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationProfileCodec.cs").read_text(encoding="utf-8")
    rectification_writer=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationWriter.cs").read_text(encoding="utf-8")
    for invariant in ("scoped-profile:","scope.Tenant.Value.ToByteArray(true)","scope.Subject.Value.ToByteArray(true)",
                      "HashSet<string>(StringComparer.Ordinal)","!seen.Add(property.Name)","seen.Count!=3",
                      "default:return null","TimeZoneInfo.TryFindSystemTimeZoneById",
                      "C06ProfileRectificationPolicy.PlanAfterMfa","C06ProfileRectificationPolicy.MatchesApplied",
                      "CryptographicOperations.ZeroMemory(plain)"):
        need(invariant in rectification_codec,"rectification profile codec invariant missing "+invariant)
    for invariant in ("IsolationLevel.Serializable","C06PrivacyResolutionPolicy.CanExecute(evidence)",
                      "CanOverwriteWithoutPreservation(evidence.Basis,evidence.NowUtc)",
                      "WHERE tenant_id=@t AND account_id=@a FOR UPDATE",
                      "C06ProtectedContent.NormalizePhoto(photo)",".ReadVerifiedAsync(scope,evidence.Plan,evidence.Target",
                      "verified.OpenAuthorized(connection,transaction,evidence,afterMfa",
                      "C06ProfileRectificationPolicy.PlanAfterMfa(evidence,source,before)",
                      "C06ProfileRectificationProfileCodec.EncodeAfterMfa",
                      "SET protected_profile=@new,updated_at_utc=@now","AND updated_at_utc=@oldtime AND protected_profile=@old",
                      "AND photo_state=@state AND (photo_png <=> @photo)",
                      "command.ExecuteNonQueryAsync(ct)!=1","readback.Photo.AsSpan().SequenceEqual(old.Photo)",
                      "CryptographicOperations.FixedTimeEquals(readback.Encrypted,encrypted)",
                      "C06ProfileRectificationPolicy.MatchesApplied(evidence,source,before,mutation,observed)"):
        need(invariant in rectification_writer,"rectification writer invariant missing "+invariant)
    need("CommitAsync(" not in rectification_writer and "BeginTransaction" not in rectification_writer,
         "rectification writer cannot own or commit a transaction")
    for invariant in ("rectification codec authentic prior C05 envelope","rectification codec changes only approved name and version",
                      "rectification codec refuses missing MFA","rectification codec refuses substituted language",
                      "rectification codec refuses changed photo","rectification codec foreign tenant denied",
                      "rectification codec foreign subject denied","rectification codec tampered ciphertext denied",
                      "rectification codec refuses unknown or malformed private schema"):
        need(invariant in resolution_tests,"rectification codec oracle missing "+invariant)
    need(rectification_fixture.count("PASS C06-11 RECTIFICATION SOURCE SQL")==1 and
         '[[ "$result" == "$expected_cas" ]]' in rectification_fixture,
         "rectification fixture must preserve exactly one terminal summary and exact CAS result")
    for invariant in ("exact rectification CAS extraction failed","stale_time stale_cipher stale_photo stale_state foreign_tenant foreign_subject",
                      "rectification exact CAS rollback restores prior profile","PASS C06-11 EXACT RECTIFICATION CAS SQL"):
        need(invariant in rectification_fixture,"rectification exact CAS SQL oracle missing "+invariant)
    need("backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationProfileCodec.cs" in workflow and "backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationWriter.cs" in workflow and
         'Link="C06ProfileRectificationProfileCodec.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8"),
         "rectification exact profile codec/writer gate missing")
    execution_up=(ROOT/"database/migrations/045_c06_profile_rectification_execution.sql").read_text(encoding="utf-8")
    execution_down=(ROOT/"database/migrations/045_c06_profile_rectification_execution.down.sql").read_text(encoding="utf-8")
    photo_execution_up=(ROOT/"database/migrations/047_c06_profile_photo_minimization_execution.sql").read_text(encoding="utf-8")
    photo_execution_down=(ROOT/"database/migrations/047_c06_profile_photo_minimization_execution.down.sql").read_text(encoding="utf-8")
    photo_execution_sql=cycle_executable(photo_execution_up)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",photo_execution_sql,re.I))=={"c06_privacy_profile_photo_minimization_execution"}
         and no_authority_change(photo_execution_sql)
         and not re.search(r"\b(?:INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE)\b",photo_execution_sql,re.I),
         "photo minimization execution DDL cannot seed or expand authority")
    photo_legacy=execution_up[execution_up.index("DELIMITER $$\nCREATE TRIGGER trg_c06_pnc_insert"):]
    photo_extended=photo_execution_up[photo_execution_up.index("DELIMITER $$\nCREATE TRIGGER trg_c06_pnc_insert"):]
    photo_restored,photo_count=re.subn(r"\n       OR \(p\.effect_code=4 AND au\.effect_code=4.*?AND newer_target\.request_id=rt\.request_id AND newer_target\.revision>rt\.revision\)\)\)\)",")",photo_extended,flags=re.S)
    photo_restored=photo_restored.replace("p.effect_code IN(2,3,4) AND NEW.category_execution_id IS NOT NULL","p.effect_code IN(2,3) AND NEW.category_execution_id IS NOT NULL")
    need(photo_count==3 and photo_restored==photo_legacy and photo_execution_down.endswith(photo_legacy),
         "photo minimization must preserve and restore all 045 guards exactly")
    for invariant in ("p.effect_code=4","q.right_code='erase'","b.hold_state=1","pf.photo_state=0 AND pf.photo_png IS NULL",
                      "NEW.after_profile_commitment=rs.profile_commitment","NEW.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))",
                      "c.consumed_at_utc=NEW.recorded_at_utc","f.last_accepted_step=c.accepted_step",
                      "rs.recorded_at_utc<=c.issued_at_utc","rx.after_profile_commitment=rs.profile_commitment",
                      "trg_c06_ppme_no_update","trg_c06_ppme_no_delete","rx.execution_id=NEW.category_execution_id"):
        need(invariant in photo_execution_up,"photo minimization execution boundary missing "+invariant)
    need("WHERE p.effect_code=4" in photo_execution_down and "history must be preserved" in photo_execution_down,
         "photo minimization must preserve proof history")
    photo_terminal=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationTerminal.cs").read_text(encoding="utf-8")
    for invariant in ("IsolationLevel.Serializable","C06PrivacyResolutionPolicy.CanExecute(evidence)",
                      "StageAfterMfaAsync(evidence,challengeHmac,intentHmac,bindingHmac",
                      "INSERT INTO c05_identity_audit","INSERT INTO c06_privacy_profile_photo_minimization_execution",
                      "INSERT INTO c06_privacy_notice_event","pf.photo_state=0 AND pf.photo_png IS NULL",
                      "C06PrivacyResolutionPolicy.Decide","throw Denied()"):
        need(invariant in photo_terminal,"photo minimization terminal boundary missing "+invariant)
    need(photo_terminal.index("StageAfterMfaAsync(evidence,challengeHmac,intentHmac,bindingHmac")<photo_terminal.index("INSERT INTO c05_identity_audit")
         <photo_terminal.index("INSERT INTO c06_privacy_profile_photo_minimization_execution")<photo_terminal.index("INSERT INTO c06_privacy_notice_event")
         <photo_terminal.index("return C06PrivacyResolutionPolicy.Decide") and "CommitAsync(" not in photo_terminal and "BeginTransaction" not in photo_terminal,
         "photo minimization terminal must stage then audit then execute then publish in caller transaction")
    for invariant in ("photo minimization execution empty reversal","photo minimization execution cannot reuse rectification proof",
                      "photo minimization execution rejected proof leaves empty history"):
        need(invariant in photo_fixture,"photo minimization execution SQL oracle missing "+invariant)
    need('Link="MySqlC06ProfilePhotoMinimizationTerminal.cs"' in photo_mysql_project and
         "photo minimization terminal weak isolation denied" in photo_writer_tests and
         "photo minimization terminal missing consumed proof denied" in photo_writer_tests and
         all(p in workflow for p in ["database/migrations/047_c06_profile_photo_minimization_execution.sql","database/migrations/047_c06_profile_photo_minimization_execution.down.sql","backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfilePhotoMinimizationTerminal.cs"]),"photo minimization terminal real test wiring missing")
    execution_sql=cycle_executable(execution_up)
    need(set(re.findall(r"\bCREATE\s+TABLE\s+(\w+)",execution_sql,re.I))=={"c06_privacy_profile_rectification_execution"}
         and no_authority_change(execution_sql)
         and not re.search(r"\b(?:INSERT\s+INTO|UPDATE\s+\w+\s+SET|DELETE\s+FROM|TRUNCATE)\b",execution_sql,re.I),
         "rectification execution migration cannot seed, mutate data or grant")
    old_notice=(ROOT/"database/migrations/042_c06_privacy_profile_access.sql").read_text(encoding="utf-8")
    old_notice=old_notice[old_notice.index("DELIMITER $$\nCREATE TRIGGER trg_c06_pnc_insert"):]
    need(execution_down.endswith(old_notice),"rectification execution reversal must restore exact 042 guards")
    new_notice=execution_up[execution_up.index("DELIMITER $$\nCREATE TRIGGER trg_c06_pnc_insert"):]
    # Remove precisely the three added effect-3 branches and the final
    # category marker extension; all prior predicates must remain byte-exact.
    restored,count=re.subn(r"\n       OR \(p\.effect_code=3 AND au\.effect_code=3.*?AND newer_target\.request_id=rt\.request_id AND newer_target\.revision>rt\.revision\)\)\)\)",")",new_notice,flags=re.S)
    restored=restored.replace("p.effect_code IN(2,3) AND NEW.category_execution_id IS NOT NULL","p.effect_code=2 AND NEW.category_execution_id IS NOT NULL")
    need(count==3 and restored==old_notice,"rectification execution may only extend three exact effect alternatives")
    for invariant in ("FOREIGN KEY(tenant_id,challenge_hmac)","UNIQUE KEY uq_c06_preffect_proof(tenant_id,challenge_hmac)",
                      "c.consumed_at_utc=NEW.recorded_at_utc","f.last_accepted_step=c.accepted_step",
                      "NEW.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))",
                      "rr.recorded_at_utc<=c.issued_at_utc","rs.profile_updated_at_utc<NEW.recorded_at_utc",
                      "rx.execution_id=NEW.category_execution_id AND rx.publication_id=NEW.publication_id",
                      "rx.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))",
                      "BEFORE UPDATE ON c06_privacy_profile_rectification_execution",
                      "BEFORE DELETE ON c06_privacy_profile_rectification_execution"):
        need(invariant in execution_up,"rectification execution invariant missing "+invariant)
    need(execution_up.count("AND b.hold_state=1")==4 and "WHERE p.effect_code=3" in execution_down
         and "C06 rectification execution history must be preserved" in execution_down,
         "rectification execution must respect hold and preserve any prepared history")
    for invariant in ("rectification execution empty reversal","rectification execution restores exact historical guards on reversal",
                      "rectification execution missing proof","rectification execution unrelated consumed proof",
                      "rectification execution no forged receipt","rectification execution no forged publication"):
        need(invariant in rectification_fixture,"rectification execution SQL oracle missing "+invariant)
    need("database/migrations/045_c06_profile_rectification_execution.sql" in workflow and "database/migrations/045_c06_profile_rectification_execution.down.sql" in workflow,
         "rectification execution exact migration CI gate missing")
    terminal=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationTerminal.cs").read_text(encoding="utf-8")
    for invariant in ("FOREIGN KEY(tenant_id,audit_id)","uq_c06_preffect_audit",
                      "aurow.actor_account_id=c.resolver_account_id","aurow.subject_account_id=q.account_id",
                      "aurow.action_code='privacy/profile-rectification/effect'","aurow.created_at_utc=NEW.recorded_at_utc"):
        need(invariant in execution_up,"rectification immutable audit link missing "+invariant)
    for invariant in ("IsolationLevel.Serializable","C06PrivacyResolutionPolicy.CanExecute(evidence)",
                      "HasConsumedProofAsync(evidence,challengeHmac,intentHmac,bindingHmac,ct)",
                      "c.consumed_at_utc=@now AND c.accepted_step IS NOT NULL","f.last_accepted_step=c.accepted_step",
                      "CryptographicOperations.FixedTimeEquals(storedIntent,intent.Span)",
                      "CryptographicOperations.FixedTimeEquals(storedBinding,binding.Span)",
                      ".MatchesCurrentAsync(scope,","StageAfterMfaAsync(evidence,commitmentKeyVersion",
                      "INSERT INTO c05_identity_audit","CRECISOL/C06/profile-rectification/audit/v1",
                      "INSERT INTO c06_privacy_profile_rectification_execution","INSERT INTO c06_privacy_notice_event",
                      "JOIN c05_identity_audit au","x.after_cipher_sha256=UNHEX(SHA2(pf.protected_profile,256))",
                      "C06PrivacyResolutionPolicy.Decide","throw Denied()"):
        need(invariant in terminal,"rectification terminal invariant missing "+invariant)
    need(terminal.index("StageAfterMfaAsync(evidence,commitmentKeyVersion")<terminal.index("INSERT INTO c05_identity_audit")
         <terminal.index("INSERT INTO c06_privacy_profile_rectification_execution")<terminal.index("INSERT INTO c06_privacy_notice_event")
         <terminal.index("return C06PrivacyResolutionPolicy.Decide"),
         "rectification terminal must validate actual effect before audit/publication")
    rectification_proof_query=terminal.split("private async Task<bool> HasConsumedProofAsync",1)[1].split("private static byte[] AuditCommitment",1)[0]
    need("LIMIT 1 FOR SHARE" in rectification_proof_query and "FOR UPDATE" not in rectification_proof_query and
         "JOIN c06_privacy_resolution_plan p" in rectification_proof_query,
         "rectification proof recheck must retain shared plan locks under read-only privileges")
    need("CommitAsync(" not in terminal and "BeginTransaction" not in terminal,
         "rectification terminal must not independently commit or begin a transaction")
    for invariant in ("replacement principal cannot append terminal evidence","rectification terminal weak isolation denied",
                      "rectification terminal missing consumed proof denied"):
        need(invariant in rectification_reader_test,"rectification terminal negative oracle missing "+invariant)
    fixture_users=re.findall(r"CREATE USER '([^']+)'@",rectification_fixture)
    need(len(fixture_users)==2 and all(1<=len(name)<=32 for name in fixture_users)
         and "c06_rect_replacement_test" in fixture_users
         and '"c06_rect_replacement_test"' in rectification_reader_test
         and "c06_rectification_replacement_test" not in rectification_fixture
         and "c06_rectification_replacement_test" not in rectification_reader_test,
         "rectification disposable MySQL principals must obey identifier length and exact identity")
    need("run_rectification_replacement terminal" in rectification_fixture and "backend/src/Crecisol.Infrastructure/Authorization/MySqlC06ProfileRectificationTerminal.cs" in workflow and
         'Link="MySqlC06ProfileRectificationTerminal.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Crecisol.C06Delegation.MySqlTests.csproj").read_text(encoding="utf-8"),
         "rectification terminal exact source gate missing")
    rectification_commitment=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationCommitment.cs").read_text(encoding="utf-8")
    for invariant in ("CRECISOL/C06/profile-rectification/confirmation-intent/v1","WriteBinding(output,b)",
                      "output.Write(commitmentKeyVersion);output.Write(replacementKeyVersion);output.Write(sourceCommitment)",
                      "G(identity.ActorId.Value);G(identity.MembershipId);G(e.SessionId)",
                      "V(i.Assessment);V(i.Attestation);V(i.Policy);V(i.Basis);V(i.Authority);V(i.Recipient);V(i.ResponseTemplate)",
                      "G(e.Policy.ApprovalEvidenceId);G(e.Basis.VerificationEvidenceId)",
                      "G(e.Authority.ApprovalEvidenceId);G(e.Recipient.VerificationEvidenceId)"):
        need(invariant in rectification_commitment,"rectification confirmation intent invariant missing "+invariant)
    for invariant in ("PrepareIntentAsync","LoadAsync(evidence,false,commitmentKeyVersion",
                      "C06ProfileRectificationPolicy.CanPrepare(evidence,prepared.Source,prepared.Before)",
                      "LoadAsync(evidence,true,commitmentKeyVersion","prepared.Verified.ConfirmationIntent(connection,transaction,evidence,intentKey.Span)",
                      "CryptographicOperations.FixedTimeEquals(actual,expectedIntent.Span)"):
        need(invariant in rectification_writer,"rectification confirmation binding invariant missing "+invariant)
    need("intentKey,intentHmac,ct))throw Denied()" in terminal and
         "source.ConfirmationIntent(intentKey,evidence,encryptionKeyVersion)" in replacement_provider,
         "rectification terminal must bind consumed MFA to exact replacement")
    for invariant in ("rectification confirmation exact intent stable before and after MFA",
                      "rectification confirmation commitment key version bound","rectification confirmation replacement key version bound",
                      "rectification confirmation source MAC bound","rectification confirmation replacement reference bound",
                      "rectification confirmation prior profile version bound","rectification confirmation authority approval bound",
                      "rectification confirmation recipient verification bound","rectification confirmation foreign proof denied",
                      "rectification confirmation active hold denied"):
        need(invariant in resolution_tests,"rectification confirmation intent oracle missing "+invariant)






    rectification_flow_test=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs").read_text(encoding="utf-8")
    rectification_flow_fixture=(ROOT/"database/tests/c06_11_profile_rectification_flow_fixture.sh").read_text(encoding="utf-8")
    need("SealPreference" in rectification_flow_test and
         "rectification only approved preference changes" in rectification_flow_test and
         "C06_RECT_PREFERENCE=language source" in notice_fixture and
         "C06_RECT_PREFERENCE=timezone source" in notice_fixture and
         "two real v2 preference effects" in notice_fixture and
         "preference reversal preserves both authenticated envelopes" in notice_fixture,
         "both authenticated preference effects and incompatible rollback must execute in the real fixture")
    # Both synthetic identity inserts must be structurally complete before
    # running the real MySQL fixture. Count commas only outside function calls.
    def rectification_sql_arity(value):
        depth=0
        count=1
        for char in value:
            if char=="(": depth+=1
            elif char==")": depth-=1
            elif char=="," and depth==0: count+=1
            need(depth>=0,"rectification seed unbalanced SQL expression")
        need(depth==0,"rectification seed unbalanced SQL expression")
        return count
    rect_seed=re.findall(r"INSERT INTO (c05_identity_account|c05_identity_membership)\(([^\n]+)\)\s*VALUES\(([^\n]+)\);",rectification_flow_fixture)
    need(len(rect_seed)==2 and {table for table,_,_ in rect_seed}=={"c05_identity_account","c05_identity_membership"},
         "rectification seed must insert both exact synthetic identity rows")
    for table,columns,values in rect_seed:
        need(rectification_sql_arity(columns)==rectification_sql_arity(values),
             "rectification seed column/value count mismatch "+table)
    need("START TRANSACTION;" in rectification_flow_fixture and "COMMIT;" in rectification_flow_fixture and
         "rectification synthetic identity and membership committed" in rectification_flow_fixture,
         "rectification seed must commit and verify each synthetic membership")
    for invariant in ("rectification genuine intake MFA","rectification genuine assessment MFA",
                      "rectification independent attestation MFA","rectification exact source staged",
                      "rectification authenticated replacement staged","rectification invalid TOTP preserves all state",
                      "rectification exact final publication INSERT privilege denied",
                      'ex.Message.Contains("INSERT command denied",StringComparison.OrdinalIgnoreCase)',
                      'ex.Message.Contains("c06_privacy_notice_event",StringComparison.Ordinal)',
                      "rectification HTTP confirmation race cache and empty denial",
                      "rectification late failure rolls back CAS MFA audit execution and publication",
                      "rectification concurrent confirmation succeeds once","rectification only approved name changes",
                      "rectification exact photo bytes preserved","rectification replay preserves committed state"):
        need(invariant in rectification_flow_test,"rectification actual flow oracle missing "+invariant)
    need("publicationDenied=true" in rectification_flow_test and
         "Check(publicationDenied," in rectification_flow_test and
         "denied=!(await Call(confirm" not in rectification_flow_test and
         "Task.WhenAll(Compete(),Compete())" in rectification_flow_test and
         "attempts.Count(x=>x.StatusCode==HttpStatusCode.OK)==1" in rectification_flow_test and
         "attempts.Count(x=>x.StatusCode==HttpStatusCode.Unauthorized)==1" in rectification_flow_test and
         "Compete()=>wire.Send(confirm,command,tokens[2],browser:true)" in rectification_flow_test,
         "rectification rollback and concurrency must prove exact final failure and one commit")
    need('source "$ROOT/database/tests/c06_11_profile_rectification_flow_fixture.sh"' in notice_fixture and
         "await ProfileRectificationFlowFixture.Run();" in notice_runner and
         "bash -n database/tests/c06_11_profile_rectification_flow_fixture.sh" in workflow and
         "populated rectification execution reversal denied" in rectification_flow_fixture and
         "SHOW GRANTS FOR 'c05_identity_local_runtime'" in rectification_flow_fixture,
         "rectification positive isolated fixture must execute after historical source oracles")
    rectification_keys=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfileRectificationKeys.cs").read_text(encoding="utf-8")
    for invariant in ("CloneFor(params byte[][] operationalKeys)","CryptographicOperations.FixedTimeEquals",
                      "ObjectDisposedException.ThrowIf","CryptographicOperations.ZeroMemory",
                      "CommitmentVersion","ReplacementVersion"):
        need(invariant in rectification_keys,"rectification key boundary missing "+invariant)
    for invariant in ("rectification keys exact versioned composition","rectification keys reject identity key reuse",
                      "rectification keys reject caller alias mutation","rectification keys zero owned copy",
                      "rectification keys disposed configuration denied"):
        need(invariant in resolution_tests,"rectification key oracle missing "+invariant)
    for invariant in ("CRECISOL_C06_PRIVACY_PROFILE_RECTIFICATION_LAB_ENABLED",
                      "rectification&&handler!=C06ProfileRectificationPolicy.Handler",
                      "RectificationWriter(Protect,Unprotect).PrepareIntentAsync",
                      "RectificationTerminal(Protect,Unprotect).StageAndPublishAsync",
                      "reread!=applied","c06-privacy-rectification-challenge"):
        need(invariant in notice_flow,"rectification integration invariant missing "+invariant)
    for before,after in (("RectificationWriter(Protect,Unprotect).PrepareIntentAsync","AcceptTotp(u,actor,stepFactor,selection.Code!,activate:false)"),
                         ("UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step","RectificationTerminal(Protect,Unprotect).StageAndPublishAsync")):
        need(notice_flow.index(before)<notice_flow.index(after),"rectification MFA/effect order drift")
    photo_keys=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationKeys.cs").read_text(encoding="utf-8")
    for invariant in ("CloneFor(params byte[][] operationalKeys)","CryptographicOperations.FixedTimeEquals",
                      "ObjectDisposedException.ThrowIf","CryptographicOperations.ZeroMemory","SourceVersion"):
        need(invariant in photo_keys,"photo minimization explicit key boundary missing "+invariant)
    for invariant in ("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_MINIMIZATION_LAB_ENABLED",
                      "minimization&&handler!=C06ProfilePhotoMinimizationPolicy.Handler",
                      "PhotoMinimizationWriter().PrepareIntentAsync","PhotoMinimizationTerminal().StageAndPublishAsync",
                      "c06-privacy-photo-minimization-challenge","recorded.Intent.Effect!=C06PrivacyResolutionEffect.CategoryMinimization",
                      "recorded.Intent.Handler!=C06ProfilePhotoMinimizationPolicy.Handler",
                      "C06ProfilePhotoMinimizationPublication"):
        need(invariant in notice_flow,"photo minimization real identity flow boundary missing "+invariant)
    need(notice_flow.index("UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step")<
         notice_flow.index("PhotoMinimizationTerminal().StageAndPublishAsync"),
         "photo minimization must consume genuine proof before terminal")
    need("backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoMinimizationKeys.cs" in workflow and
         "C06PrivacyProfilePhotoMinimizationHttpContract.EnabledFor(operation)" in transport and
         "C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields)" in transport and
         transport.index("C06PrivacyProfilePhotoMinimizationHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync(") and
         "C06PrivacyProfilePhotoMinimizationHttpContract.TryApply(operation, fields, result, out var minimizationSafe)" in transport,
         "photo minimization must use isolated flags, closed intent and safe receipt projection")
    photo_http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoMinimizationHttpContract.cs").read_text(encoding="utf-8")
    for invariant in ('row.Right!="erase"','row.Category!="profile"','C06ProfilePhotoMinimizationPublication receipt',
                      'receipt.RequestId!=request','receipt.PublicationId==request','receipt.Revision<=0',
                      'status="category-action-recorded"','disposition="pending"','effect="profile-photo-minimization"',
                      'page.NextCursor=="start"','CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RECEIPT_HTTP_LAB_ENABLED',
                      'CRECISOL_C06_PRIVACY_PHOTO_MINIMIZATION_RESOLVER_HTTP_LAB_ENABLED',
                      'C06PrivacyNoticeWriteHttpContract.IsValidIntent(syntax,fields)'):
        need(invariant in photo_http,"photo minimization HTTP closed contract missing "+invariant)
    need("C06ProfileAccessProjection" not in photo_http and "C06ProfileRectificationPublication" not in photo_http and
         "photoPngBase64" not in photo_http and "c06-profile-photo-minimization-catalog/v1:" in notice_catalog and
         "PhotoMinimizationWriter().PrepareIntentAsync" in inspection and "CryptographicOperations.ZeroMemory(verified)" in inspection and
         "backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoMinimizationHttpContract.cs" in workflow and "docs/c06/C06_11_CATALOGO_SUPRESION_FOTO_V1.json" in workflow,
         "photo minimization discovery must authenticate exact source without private payload or proof")
    photo_flow_test=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/ProfileRectificationFlowFixture.cs").read_text(encoding="utf-8")
    for invariant in ("photo minimization authentic source staged","photo minimization invalid TOTP preserves all state",
                      "photo minimization exact final publication INSERT privilege denied",
                      "photo minimization late failure rolls back CAS MFA audit execution and publication",
                      "photo minimization concurrent confirmation exactly one winner",
                      "photo minimization removes only photo preserves exact encrypted profile",
                      "photo minimization other profile fields preserved","photo minimization subject exact receipt",
                      "photo minimization withdrawn receipt denied","photo minimization replay and reads preserve committed state",
                      "photo minimization no HTTP route even with internal flag","photo minimization key reuse denied"):
        need(invariant in photo_flow_test,"photo minimization genuine flow oracle missing "+invariant)
    for invariant in ("photo minimization HTTP private authorized catalog","photo minimization HTTP catalog one exact item",
                      "photo minimization HTTP inspection metadata only","photo minimization discovery creates no proof",
                      "photo minimization HTTP discovery has no effect","photo minimization HTTP actual preparation",
                      "photo minimization HTTP challenge only","photo minimization HTTP rejects noncanonical revision",
                      "photo minimization HTTP rejects recovery code","photo minimization HTTP confirm requires CSRF",
                      "photo minimization HTTP confirmation race cache and empty denial","photo minimization HTTP positive exact minimal receipt",
                      "photo minimization projection rejects rectification receipt","photo minimization projection rejects unexpected revision",
                      "photo minimization HTTP competing proof replay denied","photo minimization HTTP resolver deactivated after mapping",
                      "photo minimization receipt flag cannot register resolver","photo minimization HTTP subject minimal receipt",
                      "photo minimization HTTP withdrawn receipt denied","photo minimization HTTP receipt deactivated after mapping"):
        need(invariant in photo_flow_test,"photo minimization HTTP oracle missing "+invariant)
    need("PhotoCompete()=>photoWire.Send(photoConfirm,photoCommand,tokens[2],browser:true)" in photo_flow_test and
         "photoAttempts.Count(x=>x.StatusCode==HttpStatusCode.OK)==1" in photo_flow_test and
         "photoAttempts.Count(x=>x.StatusCode==HttpStatusCode.Unauthorized)==1" in photo_flow_test,
         "photo minimization race must use actual Kestrel confirmation and exact denial")
    need("Task.WhenAll(PhotoCompete(),PhotoCompete())" in photo_flow_test and "Check(photoPublicationDenied," in photo_flow_test
         and 'ex.Message.Contains("c06_privacy_notice_event",StringComparison.Ordinal)' in photo_flow_test,
         "photo minimization exact final privilege rollback and concurrent oracle required")
    need("await ProfileRectificationFlowFixture.Run(photoMinimization:true);" in notice_runner and
         'Link="C06ProfilePhotoMinimizationCommitment.cs"' in (ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/Crecisol.C06Delegation.FlowTests.csproj").read_text(encoding="utf-8"),
         "photo minimization positive flow must compile exact source")
    need("C06_PROFILE_PHOTO_MINIMIZATION_FLOW_TESTS=1" in photo_fixture and "one real photo minimization effect" in photo_fixture
         and "populated photo minimization execution reversal denied" in photo_fixture,
         "photo minimization positive MySQL fixture must execute and preserve history")
    restriction_keys=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionKeys.cs").read_text(encoding="utf-8")
    restriction_flow_fixture=(ROOT/"database/tests/c06_11_profile_photo_restriction_flow_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("CloneFor(params byte[][] operationalKeys)","CryptographicOperations.FixedTimeEquals",
                      "ObjectDisposedException.ThrowIf","CryptographicOperations.ZeroMemory","SourceVersion"):
        need(invariant in restriction_keys,"restriction lab key boundary missing "+invariant)
    for invariant in ("CRECISOL_C06_PRIVACY_PROFILE_PHOTO_RESTRICTION_LAB_ENABLED","restriction&&handler!=C06ProfilePhotoRestrictionPolicy.Handler",
                      "PhotoRestrictionTerminal().PrepareIntentAsync","PhotoRestrictionTerminal().StageAndPublishAsync",
                      "c06-privacy-photo-restriction-challenge","Exact photo restriction history unavailable."):
        need(invariant in notice_flow,"restriction lab integration boundary missing "+invariant)
    need(notice_flow.index("UPDATE c06_privacy_notice_confirmation SET consumed_at_utc=@now,accepted_step=@step")<
         notice_flow.index("PhotoRestrictionTerminal().StageAndPublishAsync"),"restriction must consume genuine MFA first")
    restriction_http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoRestrictionHttpContract.cs").read_text(encoding="utf-8")
    restriction_catalog=json.loads((ROOT/"docs/c06/C06_11_CATALOGO_OPOSICION_FOTO_V1.json").read_text(encoding="utf-8"))
    need(restriction_catalog["activated_normative"]==[] and restriction_catalog["default_enabled"] is False and
         restriction_catalog["required_schema_version"]==50 and restriction_catalog["page_size"]==3 and
         restriction_catalog["maximum_candidate_rows"]==32 and
         {a["operation_code"] for a in restriction_catalog["actions"]}=={"privacy/profile-photo-restriction/"+op for op in ("catalog","inspect","prepare","confirm","read")} and
         all(a["normative_grantable"] is False and a["method"]=="POST" and a["cache_control"]=="no-store, private" and a["denied_payload"]=="empty" for a in restriction_catalog["actions"]),
         "restriction catalog exact laboratory-only authority")
    for invariant in ('row.Right!="object"','row.Category!="profile"','C06ProfilePhotoRestrictionPublication receipt',
                      'receipt.RequestId!=request','receipt.PublicationId==request','receipt.Revision<=0',
                      'status="category-action-recorded"','disposition="pending"','effect="profile-photo-restriction"',
                      'page.NextCursor=="start"','CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RECEIPT_HTTP_LAB_ENABLED',
                      'CRECISOL_C06_PRIVACY_PHOTO_RESTRICTION_RESOLVER_HTTP_LAB_ENABLED',
                      'C06PrivacyNoticeWriteHttpContract.IsValidIntent(syntax,fields)'):
        need(invariant in restriction_http,"restriction HTTP exact projection missing "+invariant)
    need("C06PrivacyProfilePhotoRestrictionHttpContract.EnabledFor(operation)" in transport and
         "C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields)" in transport and
         transport.index("C06PrivacyProfilePhotoRestrictionHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync(") and
         "C06PrivacyProfilePhotoRestrictionHttpContract.TryApply(operation, fields, result, out var restrictionSafe)" in transport and
         "C06ProfileAccessProjection" not in restriction_http and "C06ProfilePhotoMinimizationPublication" not in restriction_http and
         "photoPngBase64" not in restriction_http and
         "c06-profile-photo-restriction-catalog/v1:" in notice_catalog and
         "PhotoRestrictionTerminal().PrepareIntentAsync" in inspection and
         "CryptographicOperations.ZeroMemory(verified)" in inspection and
         "recorded.Intent.Effect!=C06PrivacyResolutionEffect.ProcessingRestriction" in notice_flow and
         "recorded.Intent.Handler!=C06ProfilePhotoRestrictionPolicy.Handler" in notice_flow and
         "C06ReadOwnNotice(u,tenant,actor,r,restriction:true)" in notice_flow and
         "n.tenant_id=@t AND n.request_id=@q AND n.subject_account_id=@a" in notice_flow and
         all(p in workflow for p in ["backend/src/Crecisol.Api/Contracts/C06PrivacyProfilePhotoRestrictionHttpContract.cs","docs/c06/C06_11_CATALOGO_OPOSICION_FOTO_V1.json"]),
         "restriction must use isolated flags, authenticated source, closed intent and own exact receipt")
    for invariant in ("restriction authentic source after real intake assessment and attestation",
                      "restriction exact final publication INSERT privilege denied",
                      "restriction late failure rolls back MFA audit execution and publication",
                      "restriction concurrent HTTP confirmation exactly one winner",
                      "restriction exact committed HTTP receipt without private content",
                      "restriction no receipt before committed effect",
                      "restriction catalog exact scope", "restriction inspection minimal metadata only",
                      "restriction discovery no effect or consumed MFA",
                      "restriction subject exact durable HTTP receipt without resolver keys",
                      "restriction receipt flag cannot enable resolver",
                      "restriction receipt foreign tenant denied",
                      "restriction receipt deactivation after mapping",
                      "restriction preserves exact ciphertext photo and timestamp","restriction deliberately no HTTP route"):
        need(invariant in photo_flow_test,"restriction positive flow oracle missing "+invariant)
    need("await ProfileRectificationFlowFixture.Run(photoRestriction:true);" in notice_runner and
         "C06_PROFILE_PHOTO_RESTRICTION_FLOW_TESTS=1" in restriction_flow_fixture and
         "populated restriction reversal denied" in restriction_flow_fixture and
         'source "$ROOT/database/tests/c06_11_profile_photo_restriction_flow_fixture.sh"' in (ROOT/"database/tests/c06_11_privacy_notice_fixture.sh").read_text(encoding="utf-8") and
         all(p in workflow for p in ["backend/src/Crecisol.Infrastructure/Authorization/C06ProfilePhotoRestrictionKeys.cs","database/tests/c06_11_profile_photo_restriction_flow_fixture.sh"]),
         "restriction lab fixture wiring missing")
    profile_gate=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Profile.cs").read_text(encoding="utf-8")
    gate_up=(ROOT/"database/migrations/050_c06_profile_photo_restriction_gate.sql").read_text(encoding="utf-8")
    gate_down=(ROOT/"database/migrations/050_c06_profile_photo_restriction_gate.down.sql").read_text(encoding="utf-8")
    for invariant in ("await u.PhotoRestrictionGateInstalledAsync()", "C06ProfilePhotoRestrictionPolicy.MayProcess",
                      "if(!photoAllowed&&r.Operation", "hasPhoto = photoAllowed", "catch(MySqlException ex) when(ex.Number is 1054 or 1142 or 1146)"):
        need(invariant in profile_gate,"ordinary photo gate missing "+invariant)
    need(profile_gate.index("await MayProcessOrdinaryPhoto")<profile_gate.index("SELECT {selectedColumns}") and
         "Environment.GetEnvironmentVariable" not in profile_gate and
         "!await u.PhotoRestrictionGateInstalledAsync()" in notice_flow,
         "ordinary gate must precede payload access; executor must require gate")
    need("GENERATED ALWAYS AS (1) VIRTUAL" in gate_up and "GRANT " not in gate_up and
         gate_down.index("CALL c06_photo_restriction_gate_assert_empty()")<gate_down.index("DROP COLUMN"),
         "schema capability or guarded reversal missing")
    for invariant in ("restriction independent instance without keys", "restriction missing ledger grant masks flag",
                      "restriction real HTTP neutral denial", "restriction denied treatments preserve ciphertext raster and timestamp",
                      "restriction survives deliberate removal and prevents new upload",
                      "restriction pre-race real HTTP raster available", "restriction concurrent ordinary read exact or neutral",
                      "restriction post-commit concurrent treatment denied",
                      "restriction concurrent batch did not deny unrelated subject by quota",
                      "restriction concurrent treatments preserve retained profile"):
        need(invariant in photo_flow_test,"ordinary enforcement oracle missing "+invariant)
    need("var racing=await Task.WhenAll(pending)" in photo_flow_test and
         'StartTogether("profile/photo",emptyFields,3)' in photo_flow_test and
         "var blocked=await Task.WhenAll(Enumerable.Range(0,4)" in photo_flow_test and
         "racing.Skip(2)" in photo_flow_test and
         photo_flow_test.index("var blocked=await Task.WhenAll")>photo_flow_test.index("restriction exact committed HTTP receipt without private content"),
         "restriction concurrency or post-commit causal order missing")
    wizard_footer=(ROOT/"frontend/src/app/ui/institutional-modal/institutional-modal.component.html").read_text(encoding="utf-8")
    restriction_browser=(ROOT/"frontend/tests/c06-privacy-review.spec.ts").read_text(encoding="utf-8")
    need("No compartas el código." in wizard_footer and "No compartas códigos ni partes." not in wizard_footer and
         "No compartas el código" in restriction_browser and "frontend/src/app/ui/institutional-modal/institutional-modal.component.html" in workflow,
         "wizard verification guidance or responsive regression missing")
    for invariant in ("legacy principal has ordinary profile access before fence", "ACCOUNT LOCK",
                      "KILL CONNECTION $legacy_photo_connection", "ERROR 3118",
                      "legacy sessions drained before schema change", "no restriction proof before cutover",
                      "legacy sessions absent after genuine restriction", "legacy principal remains fenced",
                      "DROP USER 'c06_photo_legacy_cutover_test'@'localhost'"):
        need(invariant in restriction_flow_fixture,"exclusive maintenance cutover oracle missing "+invariant)
    need(restriction_flow_fixture.index("ACCOUNT LOCK")<restriction_flow_fixture.index("KILL CONNECTION $legacy_photo_connection")<
         restriction_flow_fixture.index('apply "$gate_up"')<
         restriction_flow_fixture.index("one genuine restriction ledger execution")<
         restriction_flow_fixture.index("legacy principal remains fenced"),
         "legacy credential fencing, schema change and positive upgraded runtime control out of order")
    need("populated restriction gate reversal denied" in restriction_flow_fixture and
         all(p in workflow for p in ["backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Profile.cs","database/migrations/050_c06_profile_photo_restriction_gate.sql","database/migrations/050_c06_profile_photo_restriction_gate.down.sql"]),
         "ordinary enforcement fixture and workflow wiring missing")
    rect_http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileRectificationHttpContract.cs").read_text(encoding="utf-8")
    for invariant in ('row.Right!="rectify"','row.Category!="profile"','C06ProfileRectificationPublication receipt',
                      'receipt.RequestId!=request','receipt.PublicationId==request','receipt.Revision<=0',
                      'status="category-action-recorded"','disposition="pending"','effect="profile-rectification"',
                      'page.NextCursor=="start"',
                      'CRECISOL_C06_PRIVACY_RECTIFICATION_RECEIPT_HTTP_LAB_ENABLED',
                      'CRECISOL_C06_PRIVACY_RECTIFICATION_RESOLVER_HTTP_LAB_ENABLED',
                      'C06PrivacyNoticeWriteHttpContract.IsValidIntent(syntax,fields)'):
        need(invariant in rect_http,"rectification HTTP closed contract missing "+invariant)
    need("C06ProfileAccessProjection" not in rect_http and "photoPngBase64" not in rect_http and
         "C06PrivacyProfileRectificationHttpContract.EnabledFor(operation)" in transport and
         "C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields)" in transport and
         transport.index("C06PrivacyProfileRectificationHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync(") and
         "C06PrivacyProfileRectificationHttpContract.TryApply(operation, fields, result, out var rectificationSafe)" in transport,
         "rectification HTTP must use closed validation, projection and shared session transport")
    need("c06-profile-rectification-catalog/v1:" in notice_catalog and
         "RectificationWriter(Protect,Unprotect).PrepareIntentAsync" in inspection and
         "CryptographicOperations.ZeroMemory(verified)" in inspection,
         "rectification discovery must authenticate current source without proof or disclosure")
    for invariant in ("rectification HTTP resolver default off","rectification resolver flag cannot register subject receipt",
                      "rectification HTTP anonymous denied","rectification HTTP subject denied","rectification HTTP reviewer denied",
                      "rectification HTTP foreign tenant denied","rectification HTTP CSRF required","rectification HTTP rejects client subject",
                      "rectification HTTP exact authorized catalog","rectification HTTP catalog exact one eligible item",
                      "rectification HTTP exact inspection","rectification HTTP inspection metadata only","rectification HTTP discovery has no effect",
                      "rectification HTTP actual preparation","rectification HTTP challenge only",
                      "rectification HTTP actual positive confirmation exact protected receipt",
                      "rectification HTTP discovery issues no confirmation proof","rectification HTTP rejects noncanonical revision",
                      "rectification projection accepts complete bounded page","rectification projection rejects start as continuation",
                      "rectification projection rejects duplicate requests","rectification projection accepts exact committed receipt",
                      "rectification projection rejects typed access receipt","rectification projection rejects unexpected revision",
                      "rectification denied projection removes payload",
                      "rectification HTTP rejects recovery code","rectification HTTP confirm requires CSRF",
                      "rectification HTTP competing proof replay denied","rectification HTTP resolver deactivated after mapping",
                      "rectification receipt flag cannot register resolver","rectification HTTP subject actual receipt",
                      "rectification HTTP subject exact minimal receipt","rectification HTTP receipt resolver denied",
                      "rectification HTTP receipt rejects extra selector","rectification HTTP withdrawn recipient denied",
                      "rectification HTTP receipt deactivated after mapping"):
        need(invariant in rectification_flow_test,"rectification HTTP real wire oracle missing "+invariant)
    for invariant in ("rectification receipt unavailable before effect","rectification only subject discovers exact receipt",
                      "rectification exact explicit receipt","rectification resolver cannot read subject receipt",
                      "rectification same tenant reviewer cannot read receipt","rectification receipt cross tenant denied",
                      "rectification invented request denied","rectification malformed explicit receipt cannot fall back",
                      "rectification unrelated explicit receipt denied","rectification untrusted subject selector denied",
                      "ordinary notice cannot return rectification receipt","profile access cannot return rectification receipt",
                      "rectification receipt disabled by default","rectification receipt without keys denied",
                      "rectification withdrawn recipient denied","rectification withdrawn explicit receipt denied",
                      "rectification receipt queries preserve effect proof and profile"):
        need(invariant in rectification_flow_test,"rectification receipt oracle missing "+invariant)
    need("rectification receipt has no HTTP route even with keys and flag" in notice_test and
         "C06ProfileRectificationPublication" in rectification_flow_test,
         "rectification receipt closed typed boundary missing")
    for invariant in ("@rectify=0 OR (q.right_code='rectify' AND q.category_code='profile'",
                      "successor.revision>n.revision","LoadPreviousNotice(u,scope)",
                      "recorded.Intent.Effect!=C06PrivacyResolutionEffect.CategoryRectification",
                      "recorded.Intent.Handler!=C06ProfileRectificationPolicy.Handler",
                      "recorded.CategoryExecutionId==Guid.Empty",
                      "recorded.ResponsePublicationId!=DbId(Bytes(row,\"publication_id\"))",
                      "new C06ProfileRectificationPublication"):
        need(invariant in notice_flow,"rectification receipt evidence boundary missing "+invariant)
    rect_receipt_read=notice_flow.split("private async Task<OperationalIdentityResult> C06ReadOwnNotice",1)[1].split(
        "private async Task<OperationalIdentityResult> C06NoticeTransition",1)[0]
    need("c05_identity_scoped_profile" not in rect_receipt_read and "Unprotect(" not in rect_receipt_read and
         "AcceptTotp(" not in rect_receipt_read and "await u.Run(" not in rect_receipt_read,
         "rectification historical receipt cannot reopen private content or consume MFA")
    for invariant in ("rectification default disabled","rectification enabled without keys denied",
                      "rectification cannot reuse access authority","rectification cannot consume access confirmation",
                      "rectification foreign tenant denied","rectification no HTTP route even with keys and flag",
                      "rectification denials preserve fresh access proof, MFA counter and publication"):
        need(invariant in notice_test,"rectification integration negative oracle missing "+invariant)

    profile_sql=(ROOT/"database/migrations/042_c06_privacy_profile_access.sql").read_text(encoding="utf-8")
    profile_down=(ROOT/"database/migrations/042_c06_privacy_profile_access.down.sql").read_text(encoding="utf-8")
    profile_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.PrivacyProfileAccess.cs").read_text(encoding="utf-8")
    for ddl in (profile_sql,profile_down):
        need(not re.search(r"\b(?:GRANT|REVOKE|TRUNCATE|DELETE\s+FROM|DROP\s+DATABASE|CREATE\s+USER|ALTER\s+USER)\b",cycle_executable(ddl),re.I),
             "profile access DDL expands privilege or erases records")
    def profile_trigger(ddl,name):
        found=re.findall(r"CREATE TRIGGER "+name+r"\b[\s\S]*?END\$\$",ddl)
        need(len(found)==1,"profile access trigger inventory "+name)
        return found[0]
    for name in ("trg_c06_pnc_insert","trg_c06_pnc_consume","trg_c06_pne_insert"):
        old=profile_trigger(notice_sql,name)
        restored=profile_trigger(profile_down,name)
        need(restored==old,"profile down must restore exact 033 trigger "+name)
        expanded=profile_trigger(profile_sql,name)
        for invariant in ("p.effect_code=1 AND au.effect_code=1","p.effect_code=2 AND au.effect_code=2",
                          "q.right_code='access' AND q.category_code='profile'",
                          "rt.subject_account_id=q.account_id AND pa.subject_account_id=q.account_id",
                          "pf.updated_at_utc=pa.profile_updated_at_utc AND pf.photo_state IN(0,2)",
                          "newer_target.revision>rt.revision"):
            need(invariant in expanded,"profile persistence gate missing "+name+" "+invariant)
    need("C06 profile access history must be preserved" in profile_down and
         profile_down.index("CALL c06_profile_access_assert_empty()")<profile_down.index("DROP TRIGGER") and
         "EXISTS(SELECT 1 FROM c06_privacy_profile_access_target)" in profile_down and
         "WHERE outcome_code=4" in profile_down and "WHERE status_code=4" in profile_down,
         "profile reversal must refuse before altering populated history")
    for invariant in ("CRECISOL/C06/profile-access-target/v1","CryptographicOperations.FixedTimeEquals",
                      "pf.tenant_id=pa.tenant_id AND pf.account_id=pa.subject_account_id",
                      "n.request_id=@q AND n.subject_account_id=@a","(@latest=1 OR n.publication_id=@p)","c.consumed_at_utc=n.recorded_at_utc",
                      "b.policy_id=pol.policy_id AND b.policy_revision=pol.revision",
                      "newer.request_id=b.request_id AND newer.revision>b.revision",
                      "DecodeProfileAccess","encrypted.Length<=28"):
        need(invariant in profile_flow,"profile read security boundary missing "+invariant)
    need("CommitAsync(" not in profile_flow and "INSERT INTO" not in profile_flow and
         "DELETE FROM" not in profile_flow and "UPDATE c05_" not in profile_flow and
         'Environment.GetEnvironmentVariable("CRECISOL_C06_PRIVACY_PROFILE_ACCESS_LAB_ENABLED")!="true"' in notice_flow and
         "DecodeProfileAccess(tenant,subject,exactProfile" in notice_flow,
         "profile access must share atomic MFA without private record mutation")
    for invariant in ("profile genuine MFA intake receipt","profile genuine assessment MFA","profile independent attestation MFA",
                      "profile changed target denies old MFA intent","profile rollback preserves proof counter and publication",
                      "profile actual MFA publication contains receipt only","profile resolver cannot read private data",
                      "profile same-tenant reviewer denied","profile foreign host denied",
                      "profile subject receives exact actual profile and canonical raster","profile committed MFA replay denied",
                      "profile superseded basis denies disclosure without profile change"):
        need(invariant in notice_test,"missing executable profile oracle "+invariant)
    for invariant in ("empty profile access reversal","original notice schema restored",
                      "profile target update denied","profile target deletion denied",
                      "refused profile reversal preserves both versions","profile publication is not legal fulfilment or disposition"):
        need(invariant in notice_fixture,"missing profile migration oracle "+invariant)
    profile_http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileAccessHttpContract.cs").read_text(encoding="utf-8")
    for invariant in ('private const string Read="privacy/profile-access/read";','new[]{"requestId"}',
                      'publication.RequestId!=selected','C06ProtectedContent.NormalizePhotoBase64',
                      'disposition="pending"','expires<=now','p.DisplayName.Any(char.IsControl)'):
        need(invariant in profile_http,"profile HTTP closed projection missing "+invariant)
    for flag in profile_overlay["required_flags"]:
        need('Environment.GetEnvironmentVariable("'+flag+'")=="true"' in profile_http,
             "profile HTTP default-off gate missing "+flag)
    need("privacy/profile-access/prepare" not in profile_http and "privacy/profile-access/confirm" not in profile_http and
         "C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields)" in transport and
         transport.index("C06PrivacyProfileAccessHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync(") and
         "C06PrivacyProfileAccessHttpContract.TryApply(operation, fields, result, out var profileAccessSafe)" in transport,
         "profile HTTP must authorize exact own read through the shared transport")
    for invariant in ("profile HTTP internal flag alone cannot register read","profile HTTP flag alone cannot register read",
                      "profile HTTP requires notice runtime gate","profile HTTP requires subject session","profile HTTP denies resolver",
                      "profile HTTP denies cross-tenant host","profile HTTP rejects malformed request ID",
                      "profile HTTP rejects publication selector","profile HTTP browser requires CSRF",
                      "profile HTTP exact nine-field projection","profile HTTP does not register resolver",
                      "profile HTTP deactivation after registration","profile HTTP superseded basis denies disclosure"):
        need(invariant in notice_test,"missing profile HTTP integration oracle "+invariant)
    resolver_contract=(ROOT/"backend/src/Crecisol.Api/Contracts/C06PrivacyProfileResolverHttpContract.cs").read_text(encoding="utf-8")
    for flag in profile_resolver["required_flags"]:
        need('Environment.GetEnvironmentVariable("'+flag+'")=="true"' in resolver_contract,"profile resolver flag missing "+flag)
    for invariant in ('row.Right!="access"','row.Category!="profile"','row.Outcome!=C06PrivacyReviewOutcome.FurtherReview',
                      'C06PrivacyNoticeWriteHttpContract.IsValidIntent(syntax,fields)','C06ProfileAccessPublication receipt',
                      'receipt.RequestId!=request','status="category-action-recorded"','disposition="pending"'):
        need(invariant in resolver_contract,"profile resolver closed contract missing "+invariant)
    need("C06ProfileAccessProjection" not in resolver_contract and "photoPngBase64" not in resolver_contract and
         "C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields)" in transport and
         transport.index("C06PrivacyProfileResolverHttpContract.IsValidIntent(operation, fields)")<transport.index("await flow.ExecuteAsync("),
         "profile resolver must never project subject data or bypass parser")
    for invariant in ("profile resolver HTTP denies anonymous","profile resolver HTTP denies reviewer","profile resolver HTTP denies subject",
                      "profile resolver HTTP denies foreign host","profile resolver HTTP requires CSRF","profile resolver HTTP rejects stale plan",
                      "profile resolver HTTP exact own authorized catalog","profile resolver HTTP metadata only",
                      "profile resolver HTTP discovery has no effect","profile resolver HTTP exact preparation",
                      "profile resolver HTTP real MFA confirmation","profile resolver HTTP rejects committed replay","profile resolver HTTP disabled after registration"):
        need(invariant in notice_test,"missing profile resolver integration oracle "+invariant)
    notice_model=(ROOT/"frontend/src/app/identity/privacy-notice-client.model.ts").read_text(encoding="utf-8")
    resolver_api=(ROOT/"frontend/src/app/identity/identity-api.service.ts").read_text(encoding="utf-8")
    resolver_workspace=(ROOT/"frontend/src/app/pages/identity-workspace.component.html").read_text(encoding="utf-8")
    for invariant in ("decodeNoticeCandidate","decodeNoticePage","noticePublicationIntent","decodeNoticePublicationReceipt",
                      "r['items'].length!==3","r['nextCursor']===requestedCursor","row.requestId.toLowerCase()",
                      "revision(r['expectedRevision'],0n,maximum-1n)","revision(r['attestationRevision'],2n)",
                      "BigInt(r.revision)!==BigInt(intent.expectedRevision)+1n","r.status!==noticeStatusByOutcome[outcome]"):
        need(invariant in notice_model,"closed notice resolver contract missing "+invariant)
    for invariant in ("privacyDecisionPost(scope:", "privacyDecisionPost('notice','catalog',{cursor})",
                      "privacyDecisionPost('notice','inspect',{requestId})",
                      "privacyDecisionPost('notice','prepare',intent)",
                      "privacyDecisionPost('notice','confirm',{...intent,challenge,code})"):
        need(invariant in resolver_api,"resolver session/transport guard missing "+invariant)
    need(privileged_client_context(resolver_api,"privacyDecisionPost",successor_context),
         "resolver session/transport guard missing")
    for invariant in ("this.workflowMode===this.mode()","privacyNoticeCatalog('start')",
                      "privacyNoticeInspect(row.requestId)","noticePublicationIntent(selected)",
                      "privacyNoticePrepare(intent)","privacyNoticeConfirm(intent,row.outcome,proof.challenge,code)",
                      "this.clearProof()","this.items.set([]);this.cursor.set(null)"):
        need(invariant in review_ui,"shared resolver lifecycle guard missing "+invariant)
    need('cs-privacy-review,cs-privacy-notice-resolver' in review_ui and
         review_ui.count("async confirm(event:Event)")==1 and review_ui.count("async prepare(event:Event)")==1 and
         '<cs-privacy-notice-resolver mode="notice" />' in resolver_workspace and
         "prefix()+'-heading'" in review_template and "prefix()+'-content'" in review_template and
         "No acredita lectura, entrega externa ni cumplimiento del derecho." in review_template and
         "No acredita entrega ni autoriza modificar datos." in review_template,
         "resolver UI must share institutional lifecycle, keep unique IDs and distinguish legal fulfilment")
    for invariant in ("C06 resolver decoder enforces closed notice scope",
                      "C06 notice resolver protected publication ","C06 notice resolver hidden for ",
                      "C06 notice resolver actual server cursor only and canceled proof cleared",
                      "C06 notice resolver denied inspection discards previous candidates",
                      "C06 notice resolver uncertain ","noticeActionInsideContent(page,'Confirmar publicación',true)",
                      "resolver-mfa-","resolver-receipt-","resolver-catalog-","resolver-inspect-"):
        need(invariant in review_spec,"missing resolver UI oracle "+invariant)
    for invariant in ("decodeProfileResolverCandidate","decodeProfileResolverPage","decodeProfileResolverReceipt",
                      "r['right']!=='access'","r['category']!=='profile'","outcome!=='further-review'",
                      "r['status']!=='category-action-recorded'","BigInt(r['revision'])!==BigInt(intent.expectedRevision)+1n"):
        need(invariant in notice_model,"profile resolver client closed decoder missing "+invariant)
    for op in ("catalog","inspect","prepare","confirm"):
        need("privacyDecisionPost('profile-access','"+op+"'," in resolver_api,"profile resolver transport missing "+op)
    for invariant in ("privacyProfileResolverCatalog('start')","privacyProfileResolverInspect(row.requestId)",
                      "profileResolverIntent(selected)","privacyProfileResolverPrepare(intent)",
                      "privacyProfileResolverConfirm(intent,proof.challenge,code)","this.workflowMode===this.mode()"):
        need(invariant in review_ui,"profile resolver shared lifecycle missing "+invariant)
    need('<cs-privacy-profile-resolver mode="profile" />' in resolver_workspace and "profile-resolver" in review_ui and
         "El resolutor no consulta ni modifica el perfil." in review_template and
         "Publicación registrada" in review_template and
         "El recibo no acredita que el titular haya consultado el perfil." in review_template and
         "Revisión técnica" in review_template and
         "Versión autorizada registrada para consulta del titular." in review_ui,
         "profile resolver must stay distinct without accessing subject data")
    for invariant in ("C06 profile resolver decoder rejects cross-effect, foreign and extra data",
                      "C06 profile resolver independent publication","C06 profile resolver denied confirmation clears proof without retry",
                      "profile-resolver-catalog-","profile-resolver-inspect-","profile-resolver-mfa-","profile-resolver-receipt-",
                      "profile-resolver-receipt-details-","El recibo no acredita que el titular haya consultado el perfil.",
                      "profileReceipt().revision,{exact:true})).not.toBeVisible()",
                      "profileReceipt().publicationId,{exact:true})).toBeVisible()",
                      "profile-resolver-denied-","png.readUInt32BE(16)","page.viewportSize()?.width",
                      "for(const viewport of sizes)test('C06 profile resolver denied confirmation clears proof without retry "):
        need(invariant in review_spec,"profile resolver UI oracle missing "+invariant)
    notice_portal=(ROOT/"frontend/src/app/pages/privacy-requests.component.ts").read_text(encoding="utf-8")
    notice_template=(ROOT/"frontend/src/app/pages/privacy-requests.component.html").read_text(encoding="utf-8")
    notice_browser=(ROOT/"frontend/tests/c06-privacy-requests.spec.ts").read_text(encoding="utf-8")
    for invariant in ("Object.keys(r).length!==keys.length","q.toLowerCase()!==requestId.toLowerCase()",
                      "BigInt(revision)>9223372036854775807n","r['disposition']!=='pending'",
                      "Date.parse(date)>Date.now()+1000","new Date(Date.parse(date)).toISOString().slice(0,19)!==date.slice(0,19)","Object.freeze("):
        need(invariant in notice_model,"notice client decoder missing "+invariant)
    for invariant in ("this.clearNotice();","++this.noticeEpoch","epoch===this.noticeEpoch",
                      "this.noticeRequestId()===requestId","this.items().some(item=>item.requestId===requestId)",
                      "this.identity.privacyNotice(requestId)","if(!current())return;","this.notice.set(null)"):
        need(invariant in notice_portal,"notice UI lifecycle guard missing "+invariant)
    for invariant in ("toggleNotice(item.requestId)","[attr.aria-expanded]","aria-live=\"polite\"",
                      "La disposición de tu solicitud sigue pendiente.","ownNotice.publicationId"):
        need(invariant in notice_template,"notice UI disclosure contract missing "+invariant)
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML"):
        need(all(forbidden not in source for source in (notice_model,notice_portal,notice_template)),
             "notice UI persists or injects private content")
    for invariant in ("C06 notice decoder rejects foreign, extra or invalid response values",
                      "C06 own protected notice and pending disposition",
                      "C06 denied or malformed notice never presents a receipt",
                      "C06 late notice response cannot restore a closed or refreshed panel",
                      "await capture(page,info,'privacy-notice-'+viewport.width)",
                      "action.y+action.height<=frame.y+frame.height+1&&action.height>=43",
                      "2026-02-30T00:00:00Z","2026-01-01T24:00:00Z"):
        need(invariant in notice_browser,"missing notice Chromium oracle "+invariant)
    profile_css=(ROOT/"frontend/src/app/pages/privacy-requests.component.css").read_text(encoding="utf-8")
    need("container:privacy-profile / inline-size" in profile_css and
         "@container privacy-profile (min-width:420px)" in profile_css and
         "@container privacy-profile (min-width:680px)" in profile_css and
         "grid-column:1/-1" in profile_css and
         "grid-template-columns:repeat(2,minmax(0,1fr))" in profile_css,
         "profile layout must remain balanced with bounded readable metadata")
    need("expect(fragments).toBe(1)" in notice_browser and
         "expect(Math.abs(cards[2].y-cards[3].y)).toBeLessThanOrEqual(1)" in notice_browser,
         "profile visual findings require executable regression oracles")
    profile_model=(ROOT/"frontend/src/app/identity/privacy-profile-access-client.model.ts").read_text(encoding="utf-8")
    for invariant in ("Object.keys(row).length!==keys.length","q.toLowerCase()!==requestId.toLowerCase()",
                      "p.toLowerCase()===q.toLowerCase()","btoa(raw)!==value","read('IHDR')","read('IDAT')","read('IEND')",
                      "offset===bytes.length","row['disposition']!=='pending'","Object.freeze("):
        need(invariant in profile_model,"profile client closed decoder missing "+invariant)
    for invariant in ("this.post<unknown>('privacy/profile-access/read',{requestId})",
                      "return decodePrivacyProfileAccess(response,requestId)"):
        need(invariant in resolver_api,"profile HTTP client boundary missing "+invariant)
    for invariant in ("++this.profileEpoch","this.profileAccess.set(null)","epoch===this.profileEpoch",
                      "item.right==='access'&&item.category==='profile'","this.identity.privacyProfileAccess(requestId)",
                      "(window:pagehide)","(document:visibilitychange)","this.clearProfile();"):
        need(invariant in notice_portal,"profile client state cleanup missing "+invariant)
    for invariant in ("toggleProfile(item.requestId)","item.right==='access' && item.category==='profile'",
                      "data:image/png;base64,","ownProfile.displayName","No representa una entrega completa"):
        need(invariant in notice_template,"profile UI restricted projection missing "+invariant)
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML","bypassSecurityTrust"):
        need(all(forbidden not in source for source in (profile_model,notice_portal,notice_template)),
             "profile UI persists or injects private data")
    for invariant in ("C06 profile access decoder rejects malformed data and noncanonical media",
                      "C06 subject profile disclosure responsive","C06 denied or malformed profile disclosure never retains data",
                      "C06 late profile response cannot reopen a refreshed private panel",
                      "C06 profile disclosure closes on pagehide and does not apply to other rights",
                      "await capture(page,info,'privacy-profile-access-'+viewport.width)"):
        need(invariant in notice_browser,"missing profile Chromium oracle "+invariant)
    need('effect="profile-rectification"' in rect_http and "r['effect']!=='profile-rectification'" in notice_model and
         "decodeRectificationCandidate" in notice_model and "decodeRectificationReceipt" in notice_model,
         "rectification client must reject access/notice and malformed receipt")
    for op in ("catalog","inspect","prepare","confirm","read"):
        need("privacyDecisionPost('profile-rectification','"+op+"'," in resolver_api,
             "rectification client transport missing "+op)
    for invariant in ("++this.rectificationEpoch","epoch===this.rectificationEpoch",
                      "item.right==='rectify'&&item.category==='profile'","this.identity.privacyRectificationReceipt(requestId)",
                      "this.clearRectification();","this.rectificationReceipt.set(null)","context===this.identity.delegationContext()"):
        need(invariant in notice_portal,"rectification subject cleanup missing "+invariant)
    need("toggleRectification(item.requestId)" in notice_template and
         "no el cierre de tu solicitud" in notice_template,
         "rectification subject receipt missing or legal closure implied")
    for invariant in ("C06 rectification receipt decoder rejects cross-effect and invalid metadata",
                      "C06 subject rectification receipt responsive",
                      "C06 rectification receipt denial or malformed effect is neutral",
                      "C06 late rectification response cannot reopen refreshed panel"):
        need(invariant in notice_browser,"rectification subject browser oracle missing "+invariant)
    for invariant in ("privacyRectificationCatalog('start')","privacyRectificationInspect(row.requestId)",
                      "rectificationIntent(selected)","privacyRectificationPrepare(intent)",
                      "privacyRectificationConfirm(intent,proof.challenge,code)"):
        need(invariant in review_ui,"rectification resolver lifecycle missing "+invariant)
    need('<cs-privacy-rectification-resolver mode="rectification" />' in resolver_workspace and
         "Confirmar rectificación" in review_template and "Rectificación registrada" in review_template and
         "rectification-resolver" in review_ui and "row.right!=='rectify'" in review_ui,
         "rectification independent resolver missing")
    for invariant in ("C06 rectification client rejects cross-effect and private content",
                      "rectification-resolver-catalog-","rectification-resolver-mfa-",
                      "rectification-resolver-denied-","rectification-resolver-receipt-details-"):
        need(invariant in review_spec,"rectification resolver browser oracle missing "+invariant)
    need('effect="profile-photo-minimization"' in photo_http and "r['effect']!=='profile-photo-minimization'" in notice_model and
         "decodePhotoMinimizationCandidate" in notice_model and "decodePhotoMinimizationReceipt" in notice_model and
         "r['right']!=='erase'" in notice_model,
         "photo minimization client must use exact effect and reject other scopes")
    for op in ("catalog","inspect","prepare","confirm","read"):
        need("privacyDecisionPost('profile-photo-minimization','"+op+"'," in resolver_api,"photo minimization client transport missing "+op)
    for invariant in ("++this.photoMinimizationEpoch","epoch===this.photoMinimizationEpoch",
                      "item.right==='erase'&&item.category==='profile'","this.identity.privacyPhotoMinimizationReceipt(requestId)",
                      "this.clearPhotoMinimization();","this.photoMinimizationReceipt.set(null)","context===this.identity.delegationContext()"):
        need(invariant in notice_portal,"photo minimization subject cleanup missing "+invariant)
    need("togglePhotoMinimization(item.requestId)" in notice_template and "No acredita una purga de respaldos ni el cierre de tu solicitud." in notice_template,
         "photo minimization subject scope and copy")
    for invariant in ("C06 photo minimization receipt decoder rejects cross-effect and invalid metadata",
                      "C06 subject photo minimization receipt responsive",
                      "C06 photo minimization receipt denial or malformed effect is neutral",
                      "C06 late photo minimization response cannot reopen refreshed panel"):
        need(invariant in notice_browser,"photo minimization subject browser oracle missing "+invariant)
    for invariant in ("privacyPhotoMinimizationCatalog('start')","privacyPhotoMinimizationInspect(row.requestId)",
                      "photoMinimizationIntent(selected)","privacyPhotoMinimizationPrepare(intent)",
                      "privacyPhotoMinimizationConfirm(intent,proof.challenge,code)","row.right!=='erase'"):
        need(invariant in review_ui,"photo minimization resolver shared lifecycle missing "+invariant)
    need('<cs-privacy-photo-minimization-resolver mode="minimization" />' in resolver_workspace and
         "Confirmar supresión" in review_template and "Supresión registrada" in review_template and
         "photo-minimization-resolver" in review_ui and "La solicitud sigue abierta. Este recibo no acredita una purga de respaldos." in review_template,
         "photo minimization UI must distinguish exact effect from legal closure")
    for invariant in ("C06 photo minimization client rejects cross-effect and private content",
                      "photo-minimization-resolver-catalog-","photo-minimization-resolver-mfa-",
                      "photo-minimization-resolver-denied-","photo-minimization-resolver-receipt-details-"):
        need(invariant in review_spec,"photo minimization resolver browser oracle missing "+invariant)
    need("r['effect']!=='profile-photo-restriction'" in notice_model and
         "r['right']!=='object'" in notice_model and "decodePhotoRestrictionReceipt" in notice_model and
         "decodePhotoRestrictionCandidate" in notice_model,"restriction client exact effect and scope")
    for op in ("catalog","inspect","prepare","confirm","read"):
        need("privacyDecisionPost('profile-photo-restriction','"+op+"'," in resolver_api,"restriction client transport missing "+op)
    for invariant in ("++this.photoRestrictionEpoch","epoch===this.photoRestrictionEpoch",
                      "item.right==='object'&&item.category==='profile'","this.identity.privacyPhotoRestrictionReceipt(requestId)",
                      "this.clearPhotoRestriction();","this.photoRestrictionReceipt.set(null)","context===this.identity.delegationContext()"):
        need(invariant in notice_portal,"restriction subject cleanup missing "+invariant)
    need("togglePhotoRestriction(item.requestId)" in notice_template and "ni cerrar tu solicitud" in notice_template and
         "++this.profilePhotoEpoch;this.photo.set('');" in resolver_api and "epoch !== this.profilePhotoEpoch" in resolver_api,
         "restriction receipt scope, copy and local raster invalidation")
    need("photoRestrictionContext = signal<number | null>(null)" in resolver_api and
         "this.photoRestrictionContext() === this.delegationContext()" in resolver_api and
         "this.photoRestrictionContext.set(null)" in resolver_api and
         "if (result.hasPhoto && !this.photoRestrictionKnown())" in resolver_api and
         "if (!current()) throw new Error('identity_unavailable');" in resolver_api and
         "const pixels = await canonicalPhotoPixels(file);" in resolver_api and
         "this.identity.rememberOwnPhotoRestriction(context)" in notice_portal and
         "@if (identity.photoRestrictionKnown())" in resolver_workspace and
         "Carga de fotografía restringida" in resolver_workspace and
         "await expect(addPhoto).toHaveCount(0)" in notice_browser and
         "Closing the receipt must not revive a forbidden upload" in notice_browser,
         "verified own restriction presentation, context isolation or photo action regression missing")
    for invariant in ("C06 photo restriction receipt decoder rejects cross-effect and invalid metadata",
                      "C06 subject photo restriction receipt responsive",
                      "C06 photo restriction receipt denial or malformed effect is neutral",
                      "C06 late photo restriction response cannot reopen refreshed panel",
                      "C06 photo restriction pagehide invalidates delayed receipt"):
        need(invariant in notice_browser,"restriction subject browser oracle missing "+invariant)
    for invariant in ("privacyPhotoRestrictionCatalog('start')","privacyPhotoRestrictionInspect(row.requestId)",
                      "photoRestrictionIntent(selected)","privacyPhotoRestrictionPrepare(intent)",
                      "privacyPhotoRestrictionConfirm(intent,proof.challenge,code)","row.right!=='object'"):
        need(invariant in review_ui,"restriction resolver shared lifecycle missing "+invariant)
    need('<cs-privacy-photo-restriction-resolver mode="restriction" />' in resolver_workspace and
         "Confirmar oposición" in review_template and "Oposición registrada" in review_template and
         "La solicitud sigue abierta. El recibo no acredita eliminación de datos." in review_template,
         "restriction UI distinguishes exact effect from final disposition")
    for invariant in ("C06 photo restriction client rejects cross-effect and private content",
                      "photo-restriction-resolver-catalog-","photo-restriction-resolver-mfa-",
                      "photo-restriction-resolver-denied-","photo-restriction-resolver-receipt-details-",
                      "C06 photo restriction cached navigation discards MFA"):
        need(invariant in review_spec,"restriction resolver browser oracle missing "+invariant)
    owner_policy=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06OwnerAdministrationPolicy.cs").read_text(encoding="utf-8")
    owner_contracts=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/OwnerAdministrationContracts.cs").read_text(encoding="utf-8")
    owner_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Program.cs").read_text(encoding="utf-8")
    for invariant in ('c.OwnerRole is not ("OWNER" or "tenant-owner")',
                      "a.Owner!=id.ActorId","a.OwnerMembershipId!=id.MembershipId",
                      "a.OwnerAccountRevision!=id.AccountRevision","a.OwnerMembershipRevision!=id.MembershipRevision",
                      "b.AuthorityRevision!=a.Revision","a.ApprovalReference==Guid.Empty","b.ApprovalReference!=a.ApprovalReference","a.RevokedAtUtc is not null",
                      "(a.Actions&required)!=required","(a.Actions&~allowed)!=0","ent.Revision!=b.EntitlementRevision",
                      "p.Intent==i","p.SessionId==c.SessionId","p.FactorId==c.FactorId","p.FactorRevision==c.FactorRevision",
                      "p.HostRevision==id.HostRevision","p.CatalogRevision==id.TenantCatalogRevision","p.ConsumedAtUtc==n",
                      'C06RegisteredRoleCode.IsValid(i.RoleCode)',
                      "c.Authority.Scope is not null","e.ExistingById is not null||e.ExistingByCode is not null",
                      "e.ExistingByCode!=role","role.RetiredAtUtc is not null",
                      "i.Scope!=e.VerifiedScope","c.Authority.Scope!=i.Scope","i.Recipient==c.Identity.ActorId",
                      "recipient.MembershipRevision!=i.RecipientMembershipRevision","recipient.AccountRevision!=i.RecipientAccountRevision",
                      'recipient.RoleCode is not ("ADMIN" or "tenant-admin")',
                      "parent.Scope!=i.Scope","parent.Actor!=c.Identity.ActorId",
                      "parent.Revision!=i.ParentCeilingRevision","parent.RevokedAtUtc is not null",
                      "i.ParentCeilingRevision!=1","i.ParentRootApprovalReference==Guid.Empty",
                      "i.ParentRootApprovalReference!=e.ParentRootApprovalReference",
                      "(i.MayAssign&&!auth.MayAssign)","(i.MayRevoke&&!auth.MayRevoke)",
                      "(i.MayAssign&&!parent.MayAssign)","(i.MayRevoke&&!parent.MayRevoke)",
                      "i.SourceGrantId!=e.SourceGrantId","own.GrantRevision!=i.SourceGrantRevision",
                      "C06CaseAbacPolicy.Allows(own)","until>ownUntil","until>parent.UntilUtc","until>auth.UntilUtc",
                      "until>recipient.UntilUtc","until>c.OwnerMembershipUntilUtc","until>c.Entitlement.UntilUtc",
                      "existing.RevokedAtUtc is not null","i.ExpectedRevision!=0||e.Existing is not null",
                      "i.ParentCeilingRevision!=0||i.ParentRootApprovalReference!=Guid.Empty||i.SourceGrantId!=Guid.Empty||i.SourceGrantRevision!=0"):
        need(invariant in owner_policy,"owner administration decision invariant missing "+invariant)
    for invariant in ("owner admin creates only absent bounded role","owner admin retires exact current role",
                      "owner admin issues exact subordinate ceiling","owner admin revokes exact current ceiling",
                      "owner admin terminal revocation needs no private read","administrator cannot administer owner ceilings or catalogue",
                      "missing independent approval provenance","replaced independent approval provenance","owner label is not authority",
                      "role preparation never authorizes mutation","ceiling preparation never authorizes mutation",
                      "retired code never resurrects","role retirement is tenant-bound",
                      "owner cannot issue own ceiling","cannot amplify administrative assign flag",
                      "cannot amplify parent revoke flag","ceiling cannot substitute actual owner ABAC",
                      "parent must have trusted root approval","parent approval changed after preparation","terminal parent generation cannot issue",
                      "cannot reactivate revoked ceiling","cannot repeat ceiling revocation",
                      "ceiling cannot outlive ","owner administration evidence redacted"):
        need(invariant in owner_contracts,"missing owner administration contract "+invariant)
    need("OwnerAdministrationContracts.Run(Check,identity,scope,OwnRead());" in owner_runner and
         "OWNER ADMINISTRATION DOMAIN contracts=" in owner_runner,
         "owner administration contract runner missing")
    need("C06OwnerAdministrationPolicy" not in transport and "C06OwnerAdministrationPolicy" not in wire_fixture,
         "owner domain policy must not be substituted by HTTP")
    quota_oracle=(ROOT/"qa/c05_operational_flow_e2e.mjs").read_text(encoding="utf-8")
    for invariant in ("const abacBuckets=","const limits=[80,400,40]","const capacity=[20,20,12]",
                      "await until(()=>abacWindow()>abacStart","const response=await api('private/read',fields,token,host)",
                      "ABAC oracle contaminated by quota","C06-04 ABAC cohort ran independently of peer tenant and route quotas",
                      "C06-04 original owner-only grant still works after broad grant revocation"):
        need(invariant in quota_oracle,"ABAC real quota isolation missing "+invariant)
    owner_sql=(ROOT/"database/migrations/034_c06_owner_authority_sources.sql").read_text(encoding="utf-8")
    owner_down=(ROOT/"database/migrations/034_c06_owner_authority_sources.down.sql").read_text(encoding="utf-8")
    owner_fixture=(ROOT/"database/tests/c06_11_owner_authority_sources_fixture.sh").read_text(encoding="utf-8")
    need(set(re.findall(r"CREATE TABLE (c06_[a-z_]+)",owner_sql))==
         {"c06_owner_admin_authority","c06_owner_root_ceiling"},"owner sources scope drift")
    need(not re.search(r"(?im)^\s*(?:INSERT\s+INTO|GRANT\s|ALTER\s+TABLE|CREATE\s+USER|UPDATE\s+|DELETE\s+FROM)",owner_sql),
         "owner sources may not seed or change existing authorization")
    for invariant in ("UNIQUE KEY uq_c06_oaa_approval(tenant_id,approval_ref)",
                      "UNIQUE KEY uq_c06_orc_exact(tenant_id,owner_membership_id,branch_id,resource_id,action_id)",
                      "FOREIGN KEY(tenant_id,owner_membership_id)",
                      "FOREIGN KEY(tenant_id,owner_membership_id,branch_id,resource_id,action_id)",
                      "FOREIGN KEY(tenant_id,source_grant_id)",
                      "action_mask IN(1,2,3) AND branch_id IS NULL AND resource_id IS NULL AND action_id IS NULL",
                      "action_mask IN(4,8,12) AND branch_id IS NOT NULL AND resource_id IS NOT NULL",
                      "action_id IS NOT NULL AND action_id='identity.private.read'",
                      "action_mask=8 AND may_assign=0 AND may_revoke=0",
                      "m.role_code IN('OWNER','tenant-owner')",
                      "m.approval_revision=NEW.membership_revision",
                      "a.security_revision=NEW.account_revision",
                      "e.revision=NEW.entitlement_revision",
                      "c.revision=NEW.ceiling_revision AND c.revoked_at_utc IS NULL",
                      "c.may_assign>=NEW.may_assign AND c.may_revoke>=NEW.may_revoke",
                      "r.owner_account_id=NEW.resource_owner_account_id",
                      "g.grant_revision=NEW.source_revision AND g.revoked_at_utc IS NULL",
                      "g.granted_at_utc<=NEW.valid_from_utc AND g.expires_at_utc>=NEW.valid_until_utc",
                      "other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL",
                      "OLD.revision<>1 OR NEW.revision<>2 OR OLD.revoked_at_utc IS NOT NULL",
                      "trg_c06_oaa_no_delete BEFORE DELETE","trg_c06_orc_no_delete BEFORE DELETE"):
        need(invariant in owner_sql,"owner source integrity invariant missing "+invariant)
    need("IF EXISTS(SELECT 1 FROM c06_owner_root_ceiling)" in owner_down and
         "OR EXISTS(SELECT 1 FROM c06_owner_admin_authority)" in owner_down and
         owner_down.index("SIGNAL SQLSTATE '45000'")<owner_down.index("DROP TABLE c06_owner_root_ceiling"),
         "owner source reversal may erase authority history")
    for invariant in ("no owner source backfilled","empty owner sources reversible",
                      "non-owner cannot acquire administrative approval","foreign owner membership",
                      "nullable scoped action cannot bypass closed mask",
                      "recipient cannot bootstrap root ceiling","ambiguous owner read cannot establish root",
                      "revoked source cannot establish root","owner source transaction rollback",
                      "same authority reference isolated by tenant","colliding root reference isolated by tenant",
                      "withdrawn approval cannot revive","withdrawn root cannot revive",
                      "withdrawn root scope cannot recycle","tenant B root unchanged",
                      "ERROR 1142 ","no delegation grant minted by source",
                      "populated rollback preserves all approvals","populated rollback preserves root sources"):
        need(invariant in owner_fixture,"owner source real MySQL oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_owner_authority_sources_fixture.sh"' in harness and
         "C06_OWNER_ADMIN_SOURCE_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "owner source tests not in independent MySQL gate")
    owner_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06OwnerAuthoritySources.cs").read_text(encoding="utf-8")
    owner_reader_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/OwnerAuthoritySourcesFixture.cs").read_text(encoding="utf-8")
    mysql_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8")
    for invariant in ("transaction.Connection!=connection","transaction.IsolationLevel!=IsolationLevel.Serializable",
                      "binding.AuthorityRevision==1","binding.ApprovalReference!=Guid.Empty",
                      "au.tenant_id=@t AND au.authority_id=@authority AND au.approval_ref=@approval",
                      "au.owner_account_id=@owner AND au.owner_membership_id=@member",
                      "au.revision=1 AND au.revoked_at_utc IS NULL",
                      "e.revision=au.entitlement_revision AND e.enabled=1",
                      "au.branch_id=@b AND au.resource_id=@r","t.catalog_revision=@catalogRevision",
                      "p.root_approval_ref=@root AND p.revision=1 AND p.revoked_at_utc IS NULL",
                      "p.ceiling_revision=@ceiling AND p.source_grant_id=@source AND p.source_revision=@sourceRevision",
                      "c.revision=p.ceiling_revision AND c.revoked_at_utc IS NULL",
                      "e.revision=p.entitlement_revision AND e.revision=@entitlement",
                      "r.owner_account_id=p.resource_owner_account_id",
                      "g.grant_revision=p.source_revision AND g.revoked_at_utc IS NULL",
                      "other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL",
                      'Flag(rows,"may_assign"),Flag(rows,"may_revoke")','Utc(rows,"valid_from_utc"),Utc(rows,"valid_until_utc")',
                      "LIMIT 2 FOR SHARE","return await rows.ReadAsync(ct)?null:result;",
                      'cmd.Parameters.AddWithValue("@"+name,value)'):
        need(invariant in owner_reader,"owner source reader invariant missing "+invariant)
    need(not re.search(r"\b(?:INSERT INTO|UPDATE\s+c06_|DELETE FROM|CommitAsync|OpenAsync)\b",owner_reader,re.I) and
         all(secret not in owner_reader for secret in ("password_phc","mailbox_ciphertext","display_reference","SELECT *")),
         "owner source reader may not write or disclose credentials/content")
    for invariant in ("reader cannot inspect password","reader cannot inspect private content","reader cannot mint root",
                      "weak isolation rejected","root projection narrows raw ceiling flags and expiration",
                      "colliding independent tenant root","stale identity cannot read approval","stale identity cannot read root",
                      "tenant A binding rejected in tenant B","withdrawn root not returned",
                      "real changed entitlement invalidates still-unwithdrawn approval",
                      "real source grant revocation invalidates unwithdrawn root",
                      "completed source transaction cannot be reused"):
        need(invariant in owner_reader_tests,"missing real owner reader oracle "+invariant)
    need("OwnerAuthoritySourcesFixture.Run()" in mysql_runner and
         "C06_OWNER_ADMIN_SOURCE_TESTS=1 C06_OWNER_ADMIN_READER_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         all("run_owner_reader "+phase in owner_fixture for phase in ("current","withdrawn","stale")),
         "owner source reader not wired to actual MySQL test phases")
    need("MySqlC06OwnerAuthoritySources" not in transport,"owner sources must remain internal and unactivated")
    role_sql=(ROOT/"database/migrations/035_c06_owner_role_transition.sql").read_text(encoding="utf-8")
    role_down=(ROOT/"database/migrations/035_c06_owner_role_transition.down.sql").read_text(encoding="utf-8")
    role_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerRoles.cs").read_text(encoding="utf-8")
    role_fixture=(ROOT/"database/tests/c06_11_owner_role_flow_fixture.sh").read_text(encoding="utf-8")
    role_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/OwnerRoleFlowFixture.cs").read_text(encoding="utf-8")
    role_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/Program.cs").read_text(encoding="utf-8")
    need('<Compile Include="../../src/Crecisol.Infrastructure/Authorization/MySqlC06OwnerAuthoritySources.cs" Link="MySqlC06OwnerAuthoritySources.cs" />' in source_project and
         "internal sealed class MySqlC06OwnerAuthoritySources" in owner_reader,
         "owner reader fixture must compile the same internal source, not widen visibility")
    need(set(re.findall(r"CREATE TABLE (c06_[a-z_]+)",role_sql))=={"c06_owner_role_confirmation","c06_owner_role_event"},
         "owner role schema scope changed")
    need(not re.search(r"(?im)^\s*(?:GRANT\s|ALTER\s+TABLE|CREATE\s+USER|DELETE\s+FROM)",role_sql),
         "owner role migration must not grant or rewrite historical schema")
    for invariant in ("UNIQUE KEY uq_c06_ourc_token(challenge_hmac)",
                      "UNIQUE KEY uq_c06_ourc_step(owner_account_id,factor_id,accepted_step)",
                      "UNIQUE KEY uq_c06_oure_confirmation(tenant_id,challenge_hmac)",
                      "UNIQUE KEY uq_c06_oure_transition(tenant_id,role_id,revision)",
                      "FOREIGN KEY(tenant_id,authority_id)","FOREIGN KEY(tenant_id,role_id)",
                      "TIMESTAMPDIFF(MICROSECOND,issued_at_utc,expires_at_utc)<=300000000",
                      "au.approval_ref=NEW.approval_ref AND au.revision=NEW.authority_revision",
                      "(au.action_mask & NEW.command_code)=NEW.command_code",
                      "m.role_code IN('OWNER','tenant-owner')","e.revision=au.entitlement_revision AND e.enabled=1",
                      "NOT(NEW.binding_hmac<=>OLD.binding_hmac)","OLD.consumed_at_utc IS NOT NULL",
                      "f.last_accepted_step=NEW.accepted_step","p.consumed_at_utc=NEW.recorded_at_utc",
                      "f.last_accepted_step=p.accepted_step","p.expected_revision+1=NEW.revision",
                      "r.role_id=NEW.role_id OR r.role_code=NEW.role_code",
                      "INSERT INTO c06_delegation_role(tenant_id,role_id,role_code,revision,created_at_utc,retired_at_utc)",
                      "UPDATE c06_delegation_role SET revision=2,retired_at_utc=NEW.recorded_at_utc",
                      "IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000'",
                      "trg_c06_ourc_no_delete BEFORE DELETE","trg_c06_oure_no_update BEFORE UPDATE",
                      "trg_c06_oure_no_delete BEFORE DELETE"):
        need(invariant in role_sql,"owner role SQL guard missing "+invariant)
    need("IF EXISTS(SELECT 1 FROM c06_owner_role_event) OR EXISTS(SELECT 1 FROM c06_owner_role_confirmation)" in role_down and
         role_down.index("SIGNAL SQLSTATE '45000'")<role_down.index("DROP TABLE c06_owner_role_event"),
         "role reversal would erase proof history")
    for invariant in ('GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")!="true"',
                      "!u.VerifiedActor","!await HasCurrentTerms(u,tenant,actor)",
                      "ResolveC06TenantContextFromLockedRows","ReadAuthorityAsync(identity,i.Binding,null,ct)",
                      "role_id=@role FOR SHARE","role_code=@code FOR SHARE",
                      "C06OwnerAdministrationPolicy.CanPrepareRole(evidence)",
                      "writer.Write(id.HostRevision);writer.Write(id.TenantCatalogRevision);",
                      "writer.Write(Bytes(sessionFactor","GuidValue(c.FactorId);writer.Write(c.FactorRevision)",
                      "GuidValue(a.AuthorityId);writer.Write(a.Revision);GuidValue(a.ApprovalReference)",
                      "GuidValue(i.RoleId);writer.Write(i.RoleCode);writer.Write((int)i.Command);writer.Write(i.ExpectedRevision)",
                      'Digest("c06-owner-role-challenge",challenge)',
                      'FixedTimeEquals(Bytes(proof,"binding_hmac"),binding)',
                      'Reserve(tenant,"stepup:"+Hex(actor),8,ct)',
                      "AcceptTotp(u,actor,stepFactor,selected.Code!,activate:false)",
                      "UPDATE c06_owner_role_confirmation SET consumed_at_utc=@now,accepted_step=@step",
                      "C06OwnerAdministrationPolicy.DecideRole(evidence with {Context=proved})",
                      "INSERT INTO c06_owner_role_event","stored.ByCode!=role","role.Revision!=decision.NextRevision"):
        need(invariant in role_flow,"owner role flow guard missing "+invariant)
    # The catalog selector is the only literal owner-role route permitted in
    # transport. Both occurrences are exact validation branches, not mappings.
    # All owner routes still require the independent HTTP and writer gates.
    role_catalog_checks = (
        "!(ownerAdmin && operation == \"owner/roles/catalog\" && fields.Count == 0)) return Results.BadRequest();",
        "if (ownerAdmin && operation == \"owner/roles/catalog\" &&\n                    !C06OwnerAdminHttpContract.IsValidCatalogRequest(fields)) return Results.BadRequest();",
    )
    role_transport_gates = (
        "var ownerAdmin = C06OwnerAdminHttpContract.TryFields(operation, out var ownerFields);",
        "if (ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)) return Results.NotFound();",
        "foreach (var operation in C06OwnerAdminHttpContract.Operations.Where(C06OwnerAdminHttpContract.EnabledFor))",
        "C06OwnerAdminHttpContract.TryApply(operation, fields, result, out var ownerSafe)",
    )
    need(all(transport.count(x)==1 for x in role_catalog_checks+role_transport_gates) and
         transport.count("owner/roles/")==2,
         "owner role transport must use only exact gated catalog validation and closed receipts")
    need("INSERT INTO c06_delegation_role" not in role_flow and "UPDATE c06_delegation_role" not in role_flow and
         "CommitAsync" not in role_flow and
         "new C06OwnerRoleReceipt(" in role_flow and "new C06OwnerAdminPreparation(" in role_flow,
         "owner role flow must use atomic event and closed receipts only")
    for invariant in ("role composition disabled by default","employee cannot borrow owner authority",
                      "foreign host cannot use owner session","owner role cannot be minted",
                      "owner role preparation not registered in HTTP","another session cannot consume exact challenge",
                      "challenge cannot substitute role id","challenge cannot substitute role code","incorrect TOTP denied",
                      "real event insert privilege failure after MFA",
                      "late failure rolls back MFA, confirmation, role event and successful audit",
                      "role, proof, fresh MFA and audit commit atomically",
                      "TOTP from previous successful operation cannot be reused","retirement cannot repeat",
                      "retired role code cannot recycle","withdrawn approval invalidates pending confirmation",
                      "colliding foreign role unchanged","role administration grants no private access",
                      "concurrent owner sessions have exactly one winner",
                      "concurrent role CAS commits exactly one proof event and audit",
                      "concurrent role CAS creates exactly one active role"):
        need(invariant in role_tests,"missing real owner role oracle "+invariant)
    need("OwnerRoleFlowFixture.Run()" in role_runner and
         'source "$ROOT/database/tests/c06_11_owner_role_flow_fixture.sh"' in harness and
         "C06_OWNER_ROLE_FLOW_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         "owner role writer cannot mutate authority or role directly" in role_fixture and
         "populated down preserves owner role history" in role_fixture,
         "role flow must run with restricted disposable principals in E2")
    need(not re.search(r"GRANT\s+[^;]*?(?:INSERT|UPDATE|DELETE)[^;]*?ON crecisol_c05\.c06_delegation_role\b",role_fixture,re.I),
         "role event principal must not get direct role writes")
    for invariant in ("Convert.ToInt64(raw,CultureInfo.InvariantCulture)",
                      "if(raw is null or DBNull)","if(value<=0)",
                      "exact committed role event count","exact committed confirmation count",
                      "exact committed owner success audit count","exact numeric committed TOTP step",
                      "p.owner_account_id=@a AND p.owner_membership_id=@m AND p.factor_id=@f",
                      "p.role_id=e.role_id AND p.role_code=r.role_code AND p.expected_revision+1=e.revision",
                      "p.consumed_at_utc=e.recorded_at_utc AND p.accepted_step=@step",
                      "f.last_accepted_step=p.accepted_step AND r.revision=e.revision",
                      "r.created_at_utc=e.recorded_at_utc AND r.retired_at_utc IS NULL",
                      "e.revision=2 AND r.retired_at_utc=e.recorded_at_utc",
                      'VerifyCommit(role,1,first.Step,1,beforeAudits+1,',
                      'VerifyCommit(role,2,second.Step,2,beforeAudits+2,',
                      'VerifyCommit(staleRole,1,raceProof.Step,3,beforeAudits+3,',
                      "new CancellationTokenSource(TimeSpan.FromSeconds(95))",
                      "second.Step>first.Step","raceProof.Step>latest"):
        need(invariant in role_tests,"role persistence atomicity oracle missing "+invariant)
    need("await Accepted() is long" not in role_tests and
         not re.search(r"\bCheck\(\s*true\s*,",role_tests),
         "role fixture cannot infer persistence from CLR type or unconditional PASS")
    child_policy=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06SubordinateCeilingUsePolicy.cs").read_text(encoding="utf-8")
    child_contracts=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/SubordinateCeilingUseContracts.cs").read_text(encoding="utf-8")
    for invariant in ("issuance.EventId==Guid.Empty","i.Command!=C06CeilingAdminCommand.Issue||i.ExpectedRevision!=0",
                      "binding.AuthorityRevision!=1","i.ParentCeilingRevision!=1","p.Actor==i.Recipient",
                      "!e.TenantActive","p.CatalogRevision!=e.CurrentCatalogRevision","p.Intent!=i",
                      "p.ConsumedAtUtc!=issued","Membership(owner,tenant,p.Actor,p.MembershipId,p.AccountRevision,p.MembershipRevision,now)",
                      'owner.RoleCode is not ("OWNER" or "tenant-owner")',
                      'admin.RoleCode is not ("ADMIN" or "tenant-admin")',
                      "auth.AuthorityId!=binding.AuthorityId||auth.ApprovalReference!=binding.ApprovalReference",
                      "auth.RevokedAtUtc is not null||auth.Scope!=scope",
                      "ent.Revision!=binding.EntitlementRevision",
                      "root.Reference!=i.ParentRootApprovalReference||root.Revision!=1||root.WithdrawnAtUtc is not null",
                      "root.RecordedAtUtc>issued","root.SourceGrantId!=i.SourceGrantId||root.SourceGrantRevision!=i.SourceGrantRevision",
                      "Ceiling(approved,scope,p.Actor,p.MembershipId,now)","Ceiling(parent,scope,p.Actor,p.MembershipId,now)",
                      "Covers(parent.MayAssign,parent.MayRevoke,approved.MayAssign,approved.MayRevoke)",
                      "Covers(approved.MayAssign,approved.MayRevoke,i.MayAssign,i.MayRevoke)",
                      "Inside(parent.FromUtc,parent.UntilUtc,approved.FromUtc,approved.UntilUtc)",
                      "Inside(owner.FromUtc,owner.UntilUtc,approved.FromUtc,approved.UntilUtc)",
                      "Inside(ent.FromUtc,ent.UntilUtc,approved.FromUtc,approved.UntilUtc)",
                      'source.PermissionCode!="RESOURCE_READ"||source.MatchingGrantCount!=1||source.RevokedAtUtc is not null',
                      "source.ScopeKind==1&&source.Resource==scope.Resource&&issuance.ResourceOwner==p.Actor",
                      "source.ScopeKind==2&&source.Resource is null",
                      "child.FromUtc!=issued||child.UntilUtc!=until||child.MayAssign!=i.MayAssign||child.MayRevoke!=i.MayRevoke",
                      "return child;"):
        need(invariant in child_policy,"subordinate ceiling live provenance invariant missing "+invariant)
    for invariant in ("raw child without issuance","exclusive expiry","catalogue revision drift","suspended tenant",
                      "proof intent changed","missing session provenance","administrator cannot be root owner",
                      "recipient cannot become owner","third administration level","root exceeds parent",
                      "flag amplification","expiry amplification","exact grant not owned",
                      "subordinate evidence redacted","bounded revoke-only ceiling is not an assignment"):
        need(invariant in child_contracts,"subordinate ceiling contract missing "+invariant)
    need("SubordinateCeilingUseContracts.Run(Check);" in owner_runner and
         "SUBORDINATE CEILING USE DOMAIN contracts=" in owner_runner,
         "subordinate ceiling contracts must execute in the real domain runner")
    need("C06SubordinateCeilingUsePolicy" not in transport and "C06SubordinateCeilingUsePolicy" not in wire_fixture and
         "C06SubordinateCeilingUsePolicy" not in role_flow and "C06SubordinateCeilingUsePolicy" not in owner_reader,
         "subordinate authority domain must remain unactivated until proven persistence and reader integration")
    child_sql=(ROOT/"database/migrations/036_c06_owner_ceiling_transition.sql").read_text(encoding="utf-8")
    child_down=(ROOT/"database/migrations/036_c06_owner_ceiling_transition.down.sql").read_text(encoding="utf-8")
    child_fixture=(ROOT/"database/tests/c06_11_owner_ceiling_storage_fixture.sh").read_text(encoding="utf-8")
    need(set(re.findall(r"CREATE TABLE (c06_[a-z_]+)",child_sql))==
         {"c06_owner_ceiling_confirmation","c06_owner_ceiling_event"},"ceiling transition schema scope changed")
    need(not re.search(r"(?im)^\s*(?:GRANT\s|ALTER\s+TABLE|CREATE\s+USER|DELETE\s+FROM)",child_sql),
         "ceiling transition cannot change prior schema or privileges")
    for invariant in ("UNIQUE KEY uq_c06_oucc_token(challenge_hmac)",
                      "UNIQUE KEY uq_c06_oucc_step(owner_account_id,factor_id,accepted_step)",
                      "UNIQUE KEY uq_c06_ouce_confirmation(tenant_id,challenge_hmac)",
                      "UNIQUE KEY uq_c06_ouce_transition(tenant_id,recipient_membership_id,branch_id,resource_id,action_id,revision)",
                      "FOREIGN KEY(tenant_id,recipient_membership_id)",
                      "FOREIGN KEY(tenant_id,root_approval_ref)","FOREIGN KEY(tenant_id,source_grant_id)",
                      "owner_account_id<>recipient_account_id AND owner_membership_id<>recipient_membership_id",
                      "command_code=1 AND expected_revision=0 AND prior_issue_event_id IS NULL AND parent_revision=1",
                      "command_code=2 AND expected_revision=1 AND prior_issue_event_id IS NOT NULL AND parent_revision=0",
                      "root_approval_ref IS NULL AND source_grant_id IS NULL AND source_revision=0",
                      "resource_owner_account_id IS NULL AND may_assign=0 AND may_revoke=0 AND ceiling_until_utc IS NULL",
                      "TIMESTAMPDIFF(MICROSECOND,issued_at_utc,expires_at_utc)<=300000000",
                      "au.action_mask IN(4,8,12) AND (au.action_mask & (4*NEW.command_code))=4*NEW.command_code",
                      "au.branch_id=NEW.branch_id AND au.resource_id=NEW.resource_id AND au.action_id=NEW.action_id",
                      "au.revoked_at_utc IS NULL","e.revision=au.entitlement_revision AND e.enabled=1",
                      "m.role_code IN('OWNER','tenant-owner')",
                      "rm.account_id=NEW.recipient_account_id AND rm.approval_revision=NEW.recipient_membership_revision",
                      "ra.security_revision=NEW.recipient_account_revision",
                      "root.root_approval_ref=NEW.root_approval_ref AND root.revision=1 AND root.revoked_at_utc IS NULL",
                      "root.source_grant_id=NEW.source_grant_id AND root.source_revision=NEW.source_revision",
                      "root.resource_owner_account_id=NEW.resource_owner_account_id AND r.owner_account_id=root.resource_owner_account_id",
                      "parent.revision=root.ceiling_revision AND parent.revoked_at_utc IS NULL",
                      "parent.may_assign>=root.may_assign AND parent.may_revoke>=root.may_revoke",
                      "root.may_assign>=NEW.may_assign AND root.may_revoke>=NEW.may_revoke",
                      "au.may_assign>=NEW.may_assign AND au.may_revoke>=NEW.may_revoke",
                      "root.valid_until_utc>=NEW.ceiling_until_utc",
                      "rm.role_code IN('ADMIN','tenant-admin') AND rm.membership_state=1",
                      "g.grant_revision=root.source_revision AND g.revoked_at_utc IS NULL",
                      "other.grant_id<>g.grant_id AND other.revoked_at_utc IS NULL",
                      "old_event.event_id=NEW.prior_issue_event_id AND old_event.revision=1",
                      "old_proof.command_code=1 AND old_proof.recipient_account_id=NEW.recipient_account_id",
                      "child.valid_until_utc=old_proof.ceiling_until_utc",
                      "child.may_assign=old_proof.may_assign AND child.may_revoke=old_proof.may_revoke",
                      "NOT(NEW.binding_hmac<=>OLD.binding_hmac)",
                      "NOT(NEW.root_approval_ref<=>OLD.root_approval_ref)",
                      "NOT(NEW.prior_issue_event_id<=>OLD.prior_issue_event_id)",
                      "OLD.consumed_at_utc IS NOT NULL","f.last_accepted_step=NEW.accepted_step",
                      "f.last_accepted_step=p.accepted_step","p.expected_revision+1=NEW.revision",
                      "p.consumed_at_utc=NEW.recorded_at_utc",
                      "INSERT INTO c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id",
                      "UPDATE c06_delegation_ceiling SET revision=2,revoked_at_utc=NEW.recorded_at_utc",
                      "IF ROW_COUNT()<>1 THEN SIGNAL SQLSTATE '45000'",
                      "trg_c06_oucc_no_delete BEFORE DELETE","trg_c06_ouce_no_update BEFORE UPDATE","trg_c06_ouce_no_delete BEFORE DELETE"):
        need(invariant in child_sql,"ceiling transition persistence invariant missing "+invariant)
    proof_columns=child_sql.split("CREATE TABLE c06_owner_ceiling_confirmation (",1)[1].split(" PRIMARY KEY(tenant_id,challenge_hmac)",1)[0]
    proof_inputs={line.strip().split()[0] for line in proof_columns.splitlines() if line.strip()}-{"consumed_at_utc","accepted_step"}
    immutable_inputs=set(re.findall(r"NOT\(NEW\.([a-z_]+)<=>OLD\.\1\)",child_sql))
    need(len(proof_inputs)==37 and immutable_inputs==proof_inputs,
         "all 37 prepared inputs must be immutable; only first consumption may change")
    need("IF EXISTS(SELECT 1 FROM c06_owner_ceiling_event) OR EXISTS(SELECT 1 FROM c06_owner_ceiling_confirmation)" in child_down and
         child_down.index("SIGNAL SQLSTATE '45000'")<child_down.index("DROP TABLE c06_owner_ceiling_event"),
         "ceiling history reversal must fail closed when populated")
    for invariant in ("child cannot amplify root revoke flag","substituted source cannot prepare child",
                      "colliding foreign recipient account denied","ordinary member cannot acquire administrative ceiling",
                      "revoke approval cannot issue child","withdrawn root denies preparation",
                      "ambiguous owner source denies preparation","event without consumed proof denied",
                      "prepared flags immutable","proof requires matching stored factor step",
                      "withdrawal after preparation blocks confirmation","grant withdrawal after preparation blocks confirmation",
                      "rollback removes event","rollback removes proof consumption","rollback removes child ceiling",
                      "rollback removes synthetic factor step","exact bounded child and provenance committed",
                      "consumed proof cannot mint second event","colliding event references isolated by tenant",
                      "revocation requires exact issued child event","issue approval cannot revoke child",
                      "revocation rollback restores previous synthetic step",
                      "independent terminal revocation succeeds despite withdrawn root and source",
                      "terminal child cannot revoke twice","terminal child cannot be reactivated",
                      "foreign child remains unchanged","no private grant issued by storage test",
                      "runtime denied ceiling history","populated reversal preserves ceiling proof",
                      "synthetic proof only, no cryptographic MFA"):
        need(invariant in child_fixture,"ceiling storage real SQL oracle missing "+invariant)
    need('source "$ROOT/database/tests/c06_11_owner_ceiling_storage_fixture.sh"' in harness and
         "C06_OWNER_CEILING_STORAGE_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "ceiling transition fixture missing from isolated SQL gate")
    # Preserve the original no-grant invariant outside the one opt-in,
    # disposable reader function. Its grants are SELECT only, to one exact
    # test user; no operational role gets any new privilege.
    start=child_fixture.index("run_child_reader() {")
    end=child_fixture.index("\nrun_child_reader missing",start)
    reader_provision=child_fixture[start:end]
    storage_only=child_fixture[:start]+child_fixture[end:]
    need(not re.search(r"GRANT\s+(?:SELECT|INSERT|UPDATE|DELETE|ALL)\b[^;]*?ON\s+[^;]*c06_owner_ceiling_",storage_only,re.I) and
         "c06_owner_ceiling_" not in transport and "c06_owner_ceiling_" not in role_flow and "c06_owner_ceiling_" not in owner_reader,
         "ceiling transition storage must not grant runtime privileges or activate routes")
    grants=re.findall(r"GRANT\s+([^;]+);",reader_provision,re.I)
    need(len(grants)==12 and all(re.fullmatch(r"SELECT(?:\([a-z_,\s]+\))?\s+ON crecisol_c05\.[a-z0-9_]+\s+TO 'c06_child_reader_test'@'%'",g.strip(),re.I) for g in grants),
         "subordinate fixture grants must be SELECT only for the exact test user")
    need('[[ "${C06_OWNER_CEILING_READER_TESTS:-0}" == 1 ]] || return 0' in reader_provision and
         "binding_hmac" not in reader_provision and "password_phc" not in reader_provision and
         "mailbox_ciphertext" not in reader_provision and "display_reference" not in reader_provision and
         "DROP USER 'c06_child_reader_test'@'%'" in reader_provision,
         "subordinate fixture reader must stay opt-in and omit secret/content columns")
    child_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06SubordinateCeilingSources.cs").read_text(encoding="utf-8")
    child_reader_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/SubordinateCeilingSourcesFixture.cs").read_text(encoding="utf-8")
    for invariant in ("transaction.Connection!=connection","transaction.IsolationLevel!=IsolationLevel.Serializable",
                      'scope.Action.Value!="identity.private.read"',"expectedRevision!=1","membership==Guid.Empty",
                      "p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac",
                      "p.recipient_membership_id=ev.recipient_membership_id AND p.branch_id=ev.branch_id",
                      "om.account_id=p.owner_account_id","am.account_id=p.recipient_account_id",
                      "au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id",
                      "rt.tenant_id=p.tenant_id AND rt.root_approval_ref=p.root_approval_ref",
                      "rt.owner_account_id=p.owner_account_id AND rt.owner_membership_id=p.owner_membership_id",
                      "par.tenant_id=rt.tenant_id AND par.actor_membership_id=rt.owner_membership_id",
                      "ch.tenant_id=ev.tenant_id AND ch.actor_membership_id=ev.recipient_membership_id",
                      "src.tenant_id=p.tenant_id AND src.grant_id=p.source_grant_id",
                      "ev.tenant_id=@t AND ev.branch_id=@b AND ev.resource_id=@r",
                      "ev.recipient_membership_id=@m AND p.recipient_account_id=@a AND ev.revision=1",
                      "p.command_code=1 AND p.expected_revision=0 AND p.prior_issue_event_id IS NULL",
                      "p.consumed_at_utc=ev.recorded_at_utc AND p.accepted_step>0",
                      "p.issued_at_utc<=p.consumed_at_utc AND p.consumed_at_utc<p.expires_at_utc",
                      "au.recorded_at_utc<=p.issued_at_utc","rt.recorded_at_utc<=p.issued_at_utc",
                      'Actor(row,"proof_resource_owner"),Utc(row,"event_at")',
                      "if(await row.ReadAsync(ct))return null;",
                      "tenant_id=@t AND account_id=@owner AND branch_id=@b AND permission_code='RESOURCE_READ'",
                      "HasUniqueSourceAsync(scope,evidence.Owner.Actor,evidence.OwnerRead.GrantId,now,ct)",
                      "Id(matches,\"grant_id\")==sourceId&&!await matches.ReadAsync(ct)",
                      "C06SubordinateCeilingUsePolicy.Resolve(evidence with",
                      "MatchingGrantCount=1",
                      'cmd.Parameters.AddWithValue("@"+name,value)'):
        need(invariant in child_reader,"subordinate persisted provenance reader invariant missing "+invariant)
    need(child_reader.count("LIMIT 2 FOR SHARE")==4 and
         not re.search(r"\b(?:INSERT INTO|UPDATE\s+c06_|DELETE FROM|CommitAsync|OpenAsync)\b",child_reader,re.I) and
         all(secret not in child_reader for secret in ("password_phc","mailbox_ciphertext","display_reference","binding_hmac","SELECT *")),
         "subordinate reader must be locked, metadata-only and read-only")
    for invariant in ("internal async Task<C06DelegationCeiling?> ReadEffectiveAsync",
                      "m.tenant_id=@t AND m.membership_id=@m AND m.account_id=@a",
                      "m.approval_revision=@memberRevision AND m.membership_state=1",
                      "a.security_revision=@accountRevision AND a.account_state=1",
                      "t.lifecycle_state=3 AND t.catalog_revision=@catalogRevision",
                      'role is "ADMIN" or "tenant-admin"',"ReadAsync(scope,issuer,membership,expectedRevision,now,ct)",
                      'role is not ("OWNER" or "tenant-owner")',
                      "GREATEST(p.valid_from_utc,p.recorded_at_utc) AS effective_from",
                      "p.tenant_id=@t AND p.owner_account_id=@a AND p.owner_membership_id=@m",
                      "p.revision=1 AND p.revoked_at_utc IS NULL AND p.ceiling_revision=1",
                      "p.account_revision=@accountRevision AND p.membership_revision=@memberRevision",
                      "c.revision=p.ceiling_revision AND c.revoked_at_utc IS NULL",
                      "c.may_assign>=p.may_assign AND c.may_revoke>=p.may_revoke",
                      "e.enabled=1 AND e.revision=p.entitlement_revision",
                      "g.grant_revision=p.source_revision AND g.revoked_at_utc IS NULL",
                      "b.active=1 AND r.resource_state=1 AND r.owner_account_id=p.resource_owner_account_id",
                      "HasUniqueSourceAsync(scope,issuer,sourceId,now,ct)?effective:null"):
        need(invariant in child_reader,"common effective ceiling gate invariant missing "+invariant)
    for invariant in ("effective administrator gate equals exact historical issuance",
                      "effective owner A independent root state","effective owner B independent root state",
                      "effective root narrows the raw parent's flags and validity",
                      "effective root A binds exact owner and tenant","effective root B binds exact owner and tenant",
                      "effective gate denies cross tenant owner","effective gate denies stale issuer account revision",
                      "effective gate denies stale issuer membership revision","effective gate denies stale tenant catalog revision",
                      "effective gate denies stale ceiling revision","effective gate denies missing issuer membership",
                      "ordinary member cannot resolve effective authority","effective gate denies root scope without approval",
                      "effective root denies exclusive expiration","effective root cannot backdate authority",
                      "approved roots remain distinct from absent subordinate issuance",
                      "effective gate cannot use raw administrator ceiling","effective administrator rejects issuer revision drift"):
        need(invariant in child_reader_tests,"common effective ceiling gate real test missing "+invariant)
    for invariant in ("no password access","no mailbox access","no private content access","no binding HMAC access",
                      "no raw ceiling mutation","no approval mutation","no event minting","no proof deletion",
                      "weak isolation denied","exact bounded child reconstructed from durable issuance",
                      "colliding independent foreign event and membership isolated",
                      "tenant and recipient cannot be substituted","exact exclusive child expiration",
                      "raw owner ceiling is not a subordinate issuance","no issuance means no subordinate ceiling",
                      "root and original grant withdrawal invalidate still-active raw child",
                      "terminal child cannot authorize","entitlement revision drift invalidates still-active foreign child",
                      "real matching source ambiguity invalidates active foreign child",
                      "raw administrator ceiling exists without issuance","raw administrator ceiling cannot bypass provenance",
                      "completed transaction cannot be reused"):
        need(invariant in child_reader_tests,"subordinate real reader test missing "+invariant)
    need('<Compile Include="../../src/Crecisol.Infrastructure/Authorization/MySqlC06SubordinateCeilingSources.cs" Link="MySqlC06SubordinateCeilingSources.cs" />' in source_project and
         "SubordinateCeilingSourcesFixture.Run()" in mysql_runner and
         "C06_OWNER_CEILING_STORAGE_TESTS=1 C06_OWNER_CEILING_READER_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         all("run_child_reader "+phase in child_fixture for phase in ("missing","current","withdrawn","terminal","ambiguous","stale")),
         "subordinate fixture must execute the exact internal source in six real phases")
    for invariant in ("ceiling_race() (","two independent pending ceiling race proofs",
                      "SET SESSION TRANSACTION ISOLATION LEVEL SERIALIZABLE;",
                      "UPDATE c05_identity_mfa_factor SET last_accepted_step=1001",
                      "DO SLEEP(1);",'attempt "$ha" "$ea" a & first_pid=$!',
                      'attempt "$hb" "$eb" b & second_pid=$!',
                      'wait "$first_pid"; wait "$second_pid"',
                      '[[ "$ok_count" == 1 && "$fail_count" == 1 ]]',
                      "exactly one concurrent ceiling event committed",
                      "exactly one concurrent proof consumed",
                      "losing ceiling proof stays unconsumed",
                      "exactly one child from concurrent issuance",
                      "winning ceiling event proof factor and child match exactly",
                      "concurrent ceiling issue grants no private access",
                      "f.last_accepted_step=p.accepted_step AND p.consumed_at_utc=ev.recorded_at_utc",
                      "child.valid_from_utc=ev.recorded_at_utc AND child.valid_until_utc=p.ceiling_until_utc"):
        need(invariant in child_fixture,"concurrent ceiling storage oracle missing "+invariant)
    need('if [[ "${C06_OWNER_CEILING_READER_TESTS:-0}" == 1 ]]; then\n ceiling_race' in child_fixture,
         "concurrency fixture must be isolated from original SQL-only mode")
    need("MySqlC06SubordinateCeilingSources" not in transport and "MySqlC06SubordinateCeilingSources" not in role_flow and
         "MySqlC06SubordinateCeilingSources" not in owner_reader,
         "provenance must not be exposed directly or used as independent authority")
    # All existing opt-in delegation operations now use the same effective
    # reader. The source adapter is still not a grant or an HTTP contract.
    unit_source=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs").read_text(encoding="utf-8")
    need('or "delegation/catalog" or "delegation/inspect" or "delegation/prepare" or "delegation/confirm" or "delegation/read"' in unit_source and
         "MySqlC06SubordinateCeilingSources EffectiveCeilingSources() => new(db, tx);" in unit_source,
         "delegation provenance must share the Serializable identity transaction")
    for invariant in ("u.EffectiveCeilingSources().ReadEffectiveAsync(verifiedScope,identity.ActorId,",
                      "identity.MembershipId,inspecting?1:s.CeilingRevision,identity.AccountRevision,",
                      "identity.MembershipRevision,identity.TenantCatalogRevision,now,ct);",
                      "if(effectiveCeiling is null) return new(false);","Ceiling=effectiveCeiling,",
                      "writer.Write(e.Ceiling.MayAssign);","writer.Write(e.Ceiling.MayRevoke);",
                      "writer.Write(e.Ceiling.FromUtc.UtcTicks);","writer.Write(e.Ceiling.UntilUtc.UtcTicks);"):
        need(invariant in candidate,"effective delegation transition missing "+invariant)
    need("FROM c06_delegation_ceiling" not in candidate and
         "CRECISOL/C06/delegation/confirmation/v3" not in candidate and
         candidate.index("ReadEffectiveAsync(")<candidate.index("if(!CanPrepareCycle(e,head))")<
         candidate.index("await AcceptTotp("),"raw ceiling or stale challenge fallback in delegation transition")
    for invariant in ('g.issuer_membership_id,g.issuer_revision,g.ceiling_revision,a.issuer_account_revision',
                      "u.EffectiveCeilingSources().ReadEffectiveAsync(delegationScope,DbActor(issuer),",
                      'DbId(Bytes(row,"issuer_membership_id")),Number(row,"ceiling_revision"),',
                      'Number(row,"issuer_account_revision"),Number(row,"issuer_revision"),',
                      "identity.TenantCatalogRevision,now,ct);",
                      "if(effectiveCeiling is null || !effectiveCeiling.MayAssign ||",
                      'Utc(row,"issued_at_utc")<effectiveCeiling.FromUtc',
                      'Utc(row,"expires_at_utc")>effectiveCeiling.UntilUtc',
                      'var until=new[]{Utc(row,"effective_until_utc"),effectiveCeiling.UntilUtc}.Min();'):
        need(invariant in reader,"delegated content reader missing "+invariant)
    need(reader.index("ReadEffectiveAsync(")<reader.index("C06CaseAbacPolicy.Allows(proof)")<
         reader.index("SELECT display_reference"),"delegated content needs live provenance before ABAC and selection")
    need('request with {Operation="delegation/inspect",Fields=fields}' in catalog and
         "if(result.Allowed && result.Value is C06DelegationInspection inspection)" in catalog,
         "catalog must use the same authorized inspection, never raw candidates")
    for invariant in ("@owner=1 AND EXISTS(","FROM c06_owner_root_ceiling root",
                      "root.tenant_id=c.tenant_id AND root.owner_membership_id=c.actor_membership_id",
                      "root.ceiling_revision=c.revision AND root.entitlement_revision=@er",
                      "root.account_revision=@ar AND root.membership_revision=@mr",
                      "@owner=0 AND EXISTS(","FROM c06_owner_ceiling_event ev",
                      "p.tenant_id=ev.tenant_id AND p.challenge_hmac=ev.challenge_hmac",
                      "p.recipient_account_id=@a AND p.recipient_account_revision=@ar AND p.recipient_membership_revision=@mr",
                      "p.entitlement_revision=@er AND p.consumed_at_utc=ev.recorded_at_utc"):
        need(invariant in catalog,"catalog candidate prefilter missing "+invariant)
    for invariant in ("DelegationCandidateBatchLimit=8",
                      "JOIN c06_owner_root_ceiling rt ON rt.tenant_id=p.tenant_id AND rt.root_approval_ref=p.root_approval_ref",
                      "rt.revision=1 AND rt.revoked_at_utc IS NULL AND rt.entitlement_revision=@er",
                      "JOIN c06_owner_admin_authority au ON au.tenant_id=p.tenant_id AND au.authority_id=p.authority_id",
                      "au.revoked_at_utc IS NULL AND au.entitlement_revision=@er",
                      "recipient_account.account_state=1 AND recipient_account.mailbox_verified_at_utc IS NOT NULL",
                      "if(items.Count==DelegationPageSize)",
                      "SealDelegationCursor(lastAuthorized!,purpose,now)",
                      "lastAuthorized=row;", "scanAfter=ScanKey(rows[^1]);",
                      "if(rows.Count<DelegationPageSize+1)"):
        need(invariant in catalog,"authorized lookahead missing "+invariant)
    need("SealDelegationCursor(rows[" not in catalog and
         catalog.index("if(result.Allowed && result.Value is C06DelegationInspection inspection)")<
         catalog.index("SealDelegationCursor(lastAuthorized!,purpose,now)") and
         "return new(false);\n        }\n        finally {u.Subject=originalSubject;}" in catalog,
         "raw or uncertain candidates cannot produce continuation")
    need("empty.Items.Count==0 && empty.NextCursor is null" in tests and
         'staleCatalog.GetProperty("nextCursor").ValueKind==JsonValueKind.Null' in tests,
         "missing or stale root must expose no catalog continuation")
    for invariant in ("raw ceiling without independent root denies preparation",
                      "raw ceiling without independent root denies inspection",
                      "raw ceiling without independent root exposes no catalog entries",
                      "independent bounded root fixture recorded",
                      "assignment cannot exceed independently approved root window",
                      'offered.GetProperty("maxExpiresAtUtc").GetDateTimeOffset()==rootUntil',
                      "commercial drift tested against fresh proof",
                      "new entitlement cannot reuse old root to reissue",
                      "new entitlement cannot reuse old root to inspect",
                      "new entitlement cannot expose stale root catalog entries",
                      "new entitlement revision cannot revive prior grant",
                      "stale root rejection consumes no MFA proof or successful audit"):
        need(invariant in tests,"real HTTP root integration oracle missing "+invariant)
    for invariant in ("independent root never rebound after entitlement drift",
                      "commercial revision only advances","old root cannot be rebound to new entitlement",
                      "owner ceiling writer remains inactive"):
        need(invariant in harness,"root integration persistence oracle missing "+invariant)
    for principal in ("flow","rollback"):
        p="c06_delegation_"+principal+"_test"
        for table in ("c06_owner_root_ceiling","c06_owner_admin_authority"):
            need("GRANT SELECT ON crecisol_c05."+table+" TO '"+p+"'" in harness,
                 "fixture provenance metadata privilege missing")
        for table in ("c06_owner_ceiling_event","c06_owner_ceiling_confirmation"):
            need("ON crecisol_c05."+table+" TO '"+p+"'" in harness,
                 "fixture ceiling history column privilege missing")
        for statement in re.findall(r"GRANT\s+([^;]+);",harness,re.I):
            if p in statement and re.search(r"c06_owner_(?:root_ceiling|admin_authority|ceiling_event|ceiling_confirmation)\b",statement):
                need(statement.lstrip().startswith("SELECT") and "binding_hmac" not in statement and
                     not re.search(r"\b(?:INSERT|UPDATE|DELETE|ALL)\b",statement,re.I),
                     "fixture runtime cannot mint or mutate owner provenance")
    need("GRANT SELECT,INSERT ON crecisol_c05.c06_owner_root_ceiling TO 'c06_delegation_fixture_test'" in harness,
         "root approval must be provisioned only by isolated fixture principal")
    ceiling_writer=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerCeilings.cs").read_text(encoding="utf-8")
    for invariant in ('r.Operation is not ("owner/ceilings/prepare" or "owner/ceilings/confirm")',
                      "r.Fields.Count!=names.Length+(confirm?2:0)",
                      "expiry.Offset!=TimeSpan.Zero||expiry.Ticks%10!=0",
                      'F("priorIssueEventId")!="none"','F("rootApprovalReference")!="none"',
                      'F("sourceGrantId")!="none"',"sourceRevision!=0",
                      "code.All(char.IsAsciiDigit)",
                      "CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",
                      'r.Host.EndsWith(".example.test",StringComparison.Ordinal)',
                      "!u.VerifiedActor||u.VerifiedHost is null","HasCurrentTerms(u,tenant,actor)",
                      "m.tenant_id=@t AND m.membership_id=@m FOR SHARE",
                      'var targetAccount=Bytes(target,"account_id")',
                      "ev.tenant_id=@t AND ev.event_id=@prior AND ev.recipient_membership_id=@m",
                      "p.consumed_at_utc=ev.recorded_at_utc AND p.accepted_step>0",
                      "c.valid_until_utc=p.ceiling_until_utc AND c.may_assign=p.may_assign AND c.may_revoke=p.may_revoke",
                      'revoked_at_utc IS NULL FOR UPDATE','SELECT UTC_TIMESTAMP(6) AS trusted_now_utc',
                      "ResolveC06TenantContextFromLockedRows",
                      "ReadAuthorityAsync(identity,i.Binding,scope,ct)",
                      "ReadRootAsync(identity,scope,selected.Root,1,",
                      'DbId(Bytes(own,"grant_id"))!=root.SourceGrantId',
                      "C06OwnerAdministrationPolicy.CanPrepareCeiling(evidence)",
                      'writer.Write("CRECISOL/C06/owner-ceiling/confirmation/v1")',
                      "G(i.SourceGrantId);writer.Write(i.SourceGrantRevision);G(priorIssue)",
                      "G(id.TenantId.Value);G(id.ActorId.Value);G(id.MembershipId);G(c.SessionId)",
                      "writer.Write(id.HostRevision);writer.Write(id.TenantCatalogRevision)",
                      "G(c.FactorId);writer.Write(c.FactorRevision)",
                      "Ceiling(e.Existing);Ceiling(e.ParentCeiling)",
                      "HMACSHA256.HashData(tokenKey,data)","CryptographicOperations.ZeroMemory(data)",
                      'Number(pending,"pending")>=3',"now.AddMinutes(5)",
                      "INSERT INTO c06_owner_ceiling_confirmation",
                      'CryptographicOperations.FixedTimeEquals(Bytes(proof,"binding_hmac"),binding)',
                      'Reserve(tenant,"stepup:"+Hex(actor),8,ct)',
                      "AcceptTotp(u,actor,stepFactor,selected.Code!,activate:false)",
                      "UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc=@now,accepted_step=@step",
                      "C06OwnerAdministrationPolicy.DecideCeiling(evidence with {Context=proved})",
                      "INSERT INTO c06_owner_ceiling_event",
                      "stored.Revision!=decision.NextRevision","stored.RevokedAtUtc!=now","u.Subject=targetAccount",
                      "CryptographicOperations.ZeroMemory(binding)"):
        need(invariant in ceiling_writer,"isolated owner ceiling MFA writer invariant missing "+invariant)
    proof_insert=re.search(r"INSERT INTO c06_owner_ceiling_confirmation\s*\(([^)]+)\)\s*VALUES\(([^)]+)\)",ceiling_writer)
    need(proof_insert is not None,"owner ceiling proof INSERT must be explicit")
    need(len(proof_insert.group(1).split(","))==37 and len(proof_insert.group(2).split(","))==37,
         "owner ceiling writer must bind every persisted proof input")
    confirmation=ceiling_writer.index("var hash=Digest(")
    for before,after in (("CryptographicOperations.FixedTimeEquals","AcceptTotp("),
                         ("AcceptTotp(","UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc"),
                         ("UPDATE c06_owner_ceiling_confirmation SET consumed_at_utc","C06OwnerAdministrationPolicy.DecideCeiling"),
                         ("C06OwnerAdministrationPolicy.DecideCeiling","INSERT INTO c06_owner_ceiling_event"),
                         ("INSERT INTO c06_owner_ceiling_event","var stored=await LockTarget()")):
        need(ceiling_writer.index(before,confirmation)<ceiling_writer.index(after,confirmation),
             "owner ceiling MFA/atomicity operation order changed")
    need(not re.search(r"(?im)^\s*(INSERT INTO|UPDATE|DELETE FROM)\s+c06_delegation_ceiling\b",ceiling_writer) and
         "SELECT display_reference" not in ceiling_writer and "CommitAsync(" not in ceiling_writer,
         "owner ceiling writer cannot directly mutate ceiling, read private content or commit independently")
    # Exact laboratory dispatch only; no API mapping. Historical source checks
    # above retain the exact original code outside these explicitly reviewed edits.
    unit_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.cs").read_text(encoding="utf-8")
    auth_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.Authorized.cs").read_text(encoding="utf-8")
    need(unit_flow.count('or "owner/ceilings/prepare" or "owner/ceilings/confirm"')==1 and
         unit_flow.index('or "owner/ceilings/prepare" or "owner/ceilings/confirm"')<unit_flow.index('?IsolationLevel.Serializable:IsolationLevel.ReadCommitted;'),
         "ceiling transitions must run in the identity Serializable transaction")
    need(auth_flow.count('if (r.Operation is "owner/ceilings/prepare" or "owner/ceilings/confirm")')==1 and
         auth_flow.count("return await C06OwnerCeilingTransition(u,tenant,actor,account,member,session,factor,idle,r,ct);")==1 and
         'Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED")!="true"' in ceiling_writer and
         "owner/ceilings/" not in transport and "C06OwnerCeilingTransition" not in transport and
         "new C06OwnerCeilingReceipt(" in ceiling_writer and "new C06OwnerAdminPreparation(" in ceiling_writer,
         "only default-denied laboratory dispatch and closed receipts")
    live_ceiling=(ROOT/"backend/tests/Crecisol.C06Delegation.FlowTests/OwnerCeilingFlowFixture.cs").read_text(encoding="utf-8")
    live_sql=(ROOT/"database/tests/c06_11_owner_ceiling_flow_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("writer disabled by default","administrator cannot borrow owner approval",
                      "child cannot amplify root revocation authority","owner writer not registered in HTTP",
                      "wrong cryptographic TOTP denied","actual late event INSERT privilege failure",
                      "late failure rolls back factor, proof, event, child and successful audit",
                      "event proof exact child and factor provenance committed",
                      "two independent owner sessions hold distinct pending issue proofs",
                      "Task.WhenAll(Attempt(challenge,0),Attempt(competingChallenge,1))",
                      "concurrent owner sessions commit exactly one ceiling",
                      "losing ceiling proof remains unconsumed",
                      "losing issue proof cannot mint another ceiling",
                      "administrator confirmation commits with independent MFA",
                      "employee exact scoped private read through real HTTP",
                      'await HttpDenied("delegation/read",read,2)',
                      "fixture withdraws independent root",
                      "root withdrawal tested against fresh pending subordinate proof",
                      'await HttpDenied("delegation/confirm",Confirm(pendingIntent,pendingChallenge,pendingCode.Value),3)',
                      "withdrawn root consumes no pending admin proof, factor step, grant or success audit",
                      "fixture withdraws original owner source before terminal child revocation",
                      "foreign host cannot reuse subordinate session","terminal child cannot be revived",
                      "authorized ninth candidate proves continuation",
                      "authorized ADMIN pagination returns ten unique recipients",
                      "fixture creates second matching direct source",
                      "ten denied candidates expose neither selectors nor continuation",
                      "synthetic ambiguity witness terminally withdrawn",
                      "fresh authorized continuation before root withdrawal",
                      "withdrawn root exposes no selectors or continuation even with old cursor"):
        need(invariant in live_ceiling,"actual ceiling fixture oracle missing "+invariant)
    need("OwnerCeilingFlowFixture.Run()" in role_runner and
         'source "$ROOT/database/tests/c06_11_owner_ceiling_flow_fixture.sh"' in harness and
         "C06_OWNER_CEILING_FLOW_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "isolated live ceiling test missing from runner/gate")
    for invariant in ("actual C05 cryptographic TOTP","c06_owner_ceiling_rollback",
                      "ceiling writer cannot mutate ceiling or independent approval directly",
                      "two separate consumed real MFA proofs","terminal exact administrator child",
                      "concurrent losing ceiling proof never consumed","withdrawn root leaves subordinate proof unconsumed",
                      "only one delegated confirmation consumed","owner source withdrawal preserved","foreign source remains untouched",
                      "foreign root unchanged","no additional active direct private grant","employee never receives direct read grant",
                      "SHOW GRANTS FOR 'c05_identity_local_runtime'"):
        need(invariant in live_sql,"real ceiling SQL fixture oracle missing "+invariant)
    need(not re.search(r"(?im)GRANT\s+[^;]*\b(?:INSERT|UPDATE|DELETE|ALL)\b[^;]*ON crecisol_c05\.(?:c06_delegation_ceiling|c06_owner_admin_authority)\s",live_sql) and
         "GRANT INSERT ON crecisol_c05.c06_owner_ceiling_event TO 'c06_owner_ceiling_flow'@'%';" in live_sql and
         not re.search(r"(?im)GRANT\s+[^;]*\bINSERT\b[^;]*ON crecisol_c05\.c06_owner_ceiling_event TO 'c06_owner_ceiling_rollback'",live_sql),
         "test writer cannot mint raw ceilings or approvals; rollback principal cannot insert final event")
    need("backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.OwnerCeilings.cs" in workflow,
         "candidate ceiling writer must trigger isolated compilation")
    admin_http=(ROOT/"backend/src/Crecisol.Api/Contracts/C06OwnerAdminHttpContract.cs").read_text(encoding="utf-8")
    admin_receipts=(ROOT/"backend/src/Crecisol.Application/Identity/C06OwnerAdministrationContracts.cs").read_text(encoding="utf-8")
    for invariant in ('Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED")=="true"',
                      'Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")=="true"',
                      'Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED")=="true"',
                      "names.Any(n=>!intent.ContainsKey(n))","if(!result.Allowed)return true;",
                      "result.Value is not C06OwnerAdminPreparation proof",
                      "proof.ExpiresAtUtc>sessionUntil","proof.ExpiresAtUtc>now.AddMinutes(5)",
                      "result.Value is not C06OwnerRoleReceipt receipt","receipt.RoleId!=roleId",
                      "result.Value is not C06OwnerCeilingReceipt receipt","receipt.EventId==Guid.Empty",
                      'receipt.Status!=(command=="issue"?"issued":"revoked")',
                      'receipt.Status!=(command=="create"?"created":"retired")'):
        need(invariant in admin_http,"closed owner transport invariant missing "+invariant)
    need(admin_receipts.count("public sealed record C06Owner")==7 and admin_receipts.count("redacted;not_authorization")==7 and
         "JsonSerializer" not in admin_http and "value=result.Value" not in admin_http,
         "owner HTTP must project only sealed typed receipts")
    for invariant in ("C06OwnerAdminHttpContract.Operations.Where(C06OwnerAdminHttpContract.EnabledFor)",
                      "ownerAdmin && !C06OwnerAdminHttpContract.EnabledFor(operation)",
                      "C06OwnerAdminHttpContract.TryApply(operation, fields, result, out var ownerSafe)",
                      "browserTransport.Receipt(context, operation, ownerSafe, browserSession)",
                      'ownerAdmin && name == "code"'):
        need(invariant in transport,"owner transport gate missing "+invariant)
    for invariant in ('GetEnvironmentVariable("CRECISOL_C06_OWNER_ADMIN_HTTP_LAB_ENABLED")=="true"',
                      'Include("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED",OwnerRoleRoutes)',
                      'Include("CRECISOL_C06_OWNER_CEILING_LAB_ENABLED",OwnerCeilingRoutes)'):
        need(invariant in wire_fixture,"independent route oracle missing "+invariant)
    for source in (role_tests,live_ceiling):
        for invariant in ("HTTP opt-in alone cannot enable owner writer","owner HTTP denial is neutral",
                          "owner HTTP receipt never cacheable","owner HTTP preserves authenticated browser session",
                          "owner HTTP preparation exposes only exact challenge and expiry",
                          "owner HTTP challenge opaque","csrf:false",
                          'origin:"https://untrusted.example.test"','extraHeader:"X-Tenant-Id"',
                          'new string(\'A\',32)','await OwnerReject(',
                          "owner projection accepts bounded typed proof",
                          "owner projection rejects untyped, malformed or out-of-window preparation",
                          "owner projection accepts exact typed committed receipt",
                          "owner projection rejects wrong identity, command or receipt type",
                          "owner projection strips denied payload"):
            need(invariant in source,"real owner HTTP oracle missing "+invariant)
    need('Receipt(await OwnerHttp(confirm,Confirm(create,challenge,firstCode))' in role_tests and
         'Receipt(await OwnerHttp(confirm,Confirm(retire,retirement,second.Value),browser:false)' in role_tests and
         'OwnerHttp(confirm,Confirm(issue,proof,first.Value),who,browser:false)' in live_ceiling and
         'Receipt(await OwnerHttp(confirm,Confirm(revoke,retirement,next.Value))' in live_ceiling,
         "owner HTTP must exercise real positive transitions")
    for path in ("backend/src/Crecisol.Api/Contracts/C06OwnerAdminHttpContract.cs",
                 "backend/src/Crecisol.Application/Identity/C06OwnerAdministrationContracts.cs",
                 "docs/c06/C06_11_CATALOGO_ADMIN_PROPIETARIO_V1.json"):
        need(path in workflow,"missing owner HTTP gate path")
    owner_catalog=role_flow.split("private async Task<OperationalIdentityResult> C06OwnerRoleCatalogRead(",1)[1].split("private byte[] OwnerRoleBinding(",1)[0]
    for invariant in ('Environment.GetEnvironmentVariable("CRECISOL_C06_OWNER_ROLE_LAB_ENABLED")!="true"',
                      'Text(member,"role_code") is not ("OWNER" or "tenant-owner")','r.Fields.Count!=0',
                      "ResolveC06TenantContextFromLockedRows","HasCurrentTerms(u,tenant,actor)",
                      "au.tenant_id=@t AND au.owner_account_id=@a AND au.owner_membership_id=@m",
                      "au.account_revision=@ar AND au.membership_revision=@mr",
                      "au.revision=1 AND au.revoked_at_utc IS NULL","(au.action_mask & @mask)=@mask",
                      "e.enabled=1 AND e.revision=au.entitlement_revision","LIMIT 1 FOR SHARE",
                      "ReadAuthorityAsync(identity,binding,null,ct)",
                      'new[]{"tenant-staff","tenant-viewer","tenant-branch-manager"}',
                      "role.Revision!=1||role.RetiredAtUtc is not null","LockOwnerRole(u,intent)",
                      "C06OwnerAdministrationPolicy.CanPrepareRole(evidence)",
                      "return new(true,new C06OwnerRoleCatalog(items))"):
        need(invariant in owner_catalog,"owner role catalog authorization missing "+invariant)
    need(all(x not in owner_catalog for x in ("u.Run(","AcceptTotp(","INSERT INTO","UPDATE c06_","DELETE FROM","SELECT display_reference","Token()")),
         "role catalog must never write authorization, consume MFA or read private payload")
    need('or "owner/roles/catalog"' in unit_flow and 'r.Operation == "owner/roles/catalog"' in auth_flow and
         "return await C06OwnerRoleCatalogRead(u,tenant,actor,account,member,session,factor,idle,r,ct);" in auth_flow,
         "role discovery must be bound to authenticated Serializable flow")
    for invariant in ('["owner/roles/catalog"]=["roleCode"]','IsValidCatalogRequest(intent)','"owner/roles/catalog" or "owner/roles/prepare" or "owner/roles/confirm"',
                      "result.Value is not C06OwnerRoleCatalog catalog","catalog.Items.Count>3","!seen.Add(item.RoleCode)",
                      "!ids.Add(item.RoleId)","!PositiveRevision(item.EntitlementRevision)",
                      'item.ExpectedRevision!=(item.Command=="create"?"0":"1")'):
        need(invariant in admin_http,"closed owner role catalog projection missing "+invariant)
    for invariant in ("owner role catalog HTTP disabled by default","catalog requires owner writer flag too",
                      "catalog exposes only exact distinct role intents","catalog offers authorized create and retire without foreign role selectors",
                      "catalog never prepares or consumes MFA or appends role event",
                      "catalog projection rejects duplicate privileged malformed and untyped intent",
                      "catalog now offers exact authorized retirement","catalog omits terminal role permanently",
                      "catalog excludes withdrawn authority and uses only live approval",
                      "catalog without live approval returns no choices and changes no authority or MFA"):
        need(invariant in role_tests,"missing actual owner role catalog oracle "+invariant)
    need("both fixture approvals withdrawn and no catalog mint" in role_fixture and
         "catalog adds no hidden confirmation" in role_fixture,"missing durable role catalog no-write oracle")
    owner_editor=(ROOT/"frontend/src/app/pages/owner-role-editor.component.ts").read_text(encoding="utf-8")
    owner_template=(ROOT/"frontend/src/app/pages/owner-role-editor.component.html").read_text(encoding="utf-8")
    owner_model=(ROOT/"frontend/src/app/identity/delegation-client.model.ts").read_text(encoding="utf-8")
    owner_spec=(ROOT/"frontend/tests/c06-delegation-editor.spec.ts").read_text(encoding="utf-8")
    for invariant in ("decodeOwnerRoleCatalog","decodeOwnerRoleReceipt","exactOwnerRoleChoice",
                      "r['items'].length>3","ids.has(id.toLowerCase())","codes.has(role)",
                      "BigInt(er)>9223372036854775807n","authority.toLowerCase()===approval.toLowerCase()",
                      "r['roleId'].toLowerCase()!==choice.roleId.toLowerCase()"):
        need(invariant in owner_model,"owner role decoder guard missing "+invariant)
    for invariant in ("this.identity.delegationContext()","this.identity.ownerRoleCatalog()",
                      "this.identity.ownerRolePrepare(choice)","this.identity.ownerRoleConfirm(choice,proof.challenge,code)",
                      "this.items.set([])","this.clearProof()","form.reset()","++this.generation",
                      "this.refreshAfterClose=false","this.selected.set(null)","Date.parse(proof.expiresAtUtc)<=Date.now()",
                      "styleUrl:'./delegation-editor.component.css'"):
        need(invariant in owner_editor,"owner editor lifecycle guard missing "+invariant)
    need('@if (available())' in owner_template and 'autocomplete="one-time-code"' in owner_template and
         "El retiro es definitivo." in owner_template and "Crear un rol no concede acceso a expedientes." in owner_template,
         "owner editor missing access or terminal scope explanation")
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML","document.cookie"):
        need(forbidden not in owner_editor and forbidden not in owner_template,"owner editor persists or injects selectors")
    for forbidden in ("choice.authorityId","choice.approvalReference","choice.roleId","proof.challenge"):
        need(forbidden not in owner_template,"owner editor must not expose technical selectors")
    for invariant in ("C06 owner role decoder accepts exact intents and rejects malformed catalog or receipt",
                      "C06 owner roles accessible secure workflow",
                      "C06 owner retirement warns about terminal change and clears failed MFA",
                      "C06 owner role feature is hidden when ",
                      "C06 canceling role confirmation never repeats MFA or retains the challenge",
                      "owner-role-catalog-","owner-role-mfa-","owner-role-success-","owner-role-denial-390"):
        need(invariant in owner_spec,"owner UI coverage missing "+invariant)
    for path in ("frontend/src/app/pages/owner-role-editor.component.ts","frontend/src/app/pages/owner-role-editor.component.html"):
        need(path in workflow,"owner editor changes must trigger CI")
    ceiling_evidence=ceiling_writer.split("private async Task<OwnerCeilingEvidence?> ReadOwnerCeilingEvidence(",1)[1].split("private bool TryOwnerCeilingCursor(",1)[0]
    ceiling_catalog=ceiling_writer.split("private async Task<OperationalIdentityResult> C06OwnerCeilingCatalogRead(",1)[1].split("private static C06OwnerCeilingChoice CeilingChoice(",1)[0]
    need("ReadAuthorityAsync(identity,i.Binding,scope,ct)" in ceiling_evidence and
         "ReadRootAsync(identity,scope,selected.Root,1," in ceiling_evidence and
         "C06OwnerAdministrationPolicy.CanPrepareCeiling(evidence)" in ceiling_evidence and
         ceiling_writer.count("C06OwnerAdministrationPolicy.CanPrepareCeiling(evidence)")==1 and
         ceiling_writer.count("await ReadOwnerCeilingEvidence(u,tenant,actor,account,member,session,")==2,
         "catalog and transition must share identical locked ceiling evidence")
    for forbidden in ("u.Run(","AcceptTotp(","INSERT INTO","UPDATE c06_","DELETE FROM","SELECT display_reference","Token()"):
        need(forbidden not in ceiling_catalog and forbidden not in ceiling_evidence,"owner ceiling discovery cannot mutate or consume MFA")
    for invariant in ('Text(member,"role_code") is not ("OWNER" or "tenant-owner")','request.Fields.Count!=1',
                      'request.Fields.TryGetValue("cursor",out var cursor)',"HasCurrentTerms(u,tenant,actor)",
                      "au.tenant_id=@t AND au.owner_account_id=@a AND au.owner_membership_id=@m",
                      "au.account_revision=@ar AND au.membership_revision=@mr AND au.entitlement_revision=@er",
                      "au.revision=1 AND au.revoked_at_utc IS NULL",
                      "m.role_code IN('ADMIN','tenant-admin')","rt.owner_membership_id=au.owner_membership_id",
                      "(au.action_mask & 4)=4","(au.action_mask & 8)=8","au.may_assign AND rt.may_assign",
                      "au.may_revoke AND rt.may_revoke","LEAST(au.valid_until_utc",
                      "ORDER BY au.branch_id,au.resource_id,m.membership_id LIMIT 9",
                      "for(int batch=0;batch<8;batch++)","if(items.Count==8)",
                      "SealOwnerCeilingCursor(lastAuthorized!,purpose,now)","items.Add(CeilingChoice(selected))",
                      "DelegationCursorPurpose(u,tenant,actor,account,member,session,factor,er)",
                      '":owner-ceiling/v1:"',"TryOwnerCeilingCursor(cursor,purpose,now,out var last)"):
        need(invariant in ceiling_catalog,"owner ceiling catalogue guard missing "+invariant)
    need("if(cursor.Length!=112)return false;" in ceiling_writer and
         "expiry>now.ToUnixTimeSeconds()+300" in ceiling_writer and
         "Protect(plain,purpose)" in ceiling_writer and "Unprotect(envelope,purpose)" in ceiling_writer,
         "owner ceiling cursor must be authenticated and time-bounded")
    need('or "owner/ceilings/catalog"' in unit_flow and 'r.Operation == "owner/ceilings/catalog"' in auth_flow and
         "return await C06OwnerCeilingCatalogRead(u,tenant,actor,account,member,session,factor,idle,r,ct);" in auth_flow,
         "owner ceiling catalog must use authenticated Serializable transaction")
    for invariant in ('["owner/ceilings/catalog"]=["cursor"]','"owner/ceilings/catalog" or "owner/ceilings/prepare" or "owner/ceilings/confirm"',
                      "result.Value is not C06OwnerCeilingCatalog catalog","catalog.Items.Count>8",
                      "catalog.Items.Count!=8||!CeilingCursor(catalog.NextCursor)",
                      "!seen.Add((item.BranchId,item.ResourceId,item.MembershipId))",
                      '!NonEmptyKey(item.RootApprovalReference)','item.SourceRevision!="0"||!NonEmptyKey(item.PriorIssueEventId)'):
        need(invariant in admin_http,"closed ceiling catalogue projection missing "+invariant)
    for invariant in ("owner ceiling catalog disabled by default","owner ceiling catalog requires writer opt-in",
                      "owner ceiling ninth authorized choice proves continuation",
                      "owner ceiling pagination returns eighty-two unique ADMIN choices with narrower root flags",
                      "every eligible synthetic ADMIN represented exactly once",
                      "exact eight-plus-two final pagination","no repeated continuation",
                      "owner root remains current during ambiguity scan",
                      "exhausted scan is neutral and consumes no proof or MFA",
                      "catalogue recovers only after independently resolving ambiguous source",
                      "MEASURE C06-11 OWNER CEILING CATALOG synthetic_admins=82",
                      "owner ceiling discovery creates no proof event authority or MFA effect",
                      "ceiling catalog projection rejects malformed scope flags lifecycle and continuation",
                      "withdrawn root and grant leave only exact terminal owner revocation choice",
                      "old owner cursor cannot expose issuance after root withdrawal",
                      "terminal child is absent and catalog cannot revive withdrawn root or authority"):
        need(invariant in live_ceiling,"owner ceiling actual catalog oracle missing "+invariant)
    need("if(rows.Count<9)return new(true,new C06OwnerCeilingCatalog(items,null));" in ceiling_catalog and
         ceiling_catalog.rstrip().endswith("return new(false);\n    }") and
         "if(rows.Count<9)break;" not in ceiling_catalog,
         "owner ceiling bounded scan must prove completion or deny, never silently truncate")
    need("owner discovery never appends hidden confirmation" in live_sql and
         "owner ambiguity witness withdrawn without changing original source" in live_sql and
         "eighty-two synthetic eligible ADMIN rows retained" in live_sql and
         "MEASURE C06-11 OWNER CEILING EXACT CANDIDATE PLAN synthetic_admins=82" in live_sql and
         "EXPLAIN ANALYZE $owner_candidate_sql" in live_sql and
         "exact owner candidate SQL extraction failed" in live_sql and
         "owner discovery never mints independent authority" in live_sql,
         "durable owner ceiling catalog no-mutation oracle")
    need("this.catalogHeading()?.nativeElement.focus()" in owner_editor and
         'tabindex="-1"' in owner_template and
         "C06 successful terminal role retirement restores focus and never offers the retired role" in owner_spec and
         owner_spec.count("getByText('Acciones disponibles',{exact:true})).toBeFocused()")>=3,
         "role editor must recover keyboard focus after removing a previously focused action")
    ceiling_editor=(ROOT/"frontend/src/app/pages/owner-ceiling-editor.component.ts").read_text(encoding="utf-8")
    ceiling_template=(ROOT/"frontend/src/app/pages/owner-ceiling-editor.component.html").read_text(encoding="utf-8")
    for invariant in ("decodeOwnerCeilingPage","decodeOwnerCeilingReceipt","exactOwnerCeilingChoice",
                      "narrowOwnerCeiling","page['items'].length>8","seen.has(key)",
                      "BigInt(v)<=9223372036854775807n",
                      "assign&&choice.mayAssign!=='true'","revoke&&choice.mayRevoke!=='true'",
                      "Math.min(Date.now()+minutes*60_000,Date.parse(choice.expiresAtUtc))"):
        need(invariant in owner_model,"owner ceiling client decoder or narrowing missing "+invariant)
    for invariant in ("this.identity.delegationContext()","this.identity.ownerCeilingCatalog(next)",
                      "this.identity.ownerCeilingPrepare(intent)","this.identity.ownerCeilingConfirm(intent,proof.challenge,code)",
                      "narrowOwnerCeiling(choice","this.clearProof()","form.reset()","++this.generation",
                      "this.items.set([]);this.cursor.set(null)","this.intent.set(null)","this.selected.set(null)",
                      "this.heading()?.nativeElement.focus()","Date.parse(proof.expiresAtUtc)<=Date.now()",
                      "styleUrl:'./delegation-editor.component.css'"):
        need(invariant in ceiling_editor,"ceiling editor lifecycle guard missing "+invariant)
    need('@if (available())' in ceiling_template and 'autocomplete="one-time-code"' in ceiling_template and
         'tabindex="-1"' in ceiling_template and "El retiro es definitivo." in ceiling_template and
         'Un límite no concede acceso directo al expediente.' in ceiling_template,
         "ceiling editor must explain authority and terminal consequences")
    for forbidden in ("localStorage","sessionStorage","indexedDB","innerHTML","document.cookie"):
        need(forbidden not in ceiling_editor and forbidden not in ceiling_template,"ceiling editor persists or injects selectors")
    for forbidden in ("choice.authorityId","choice.approvalReference","choice.rootApprovalReference","choice.sourceGrantId",
                      "prepared.authorityId","prepared.approvalReference","prepared.rootApprovalReference","prepared.sourceGrantId","proof.challenge"):
        need(forbidden not in ceiling_template,"ceiling editor must not expose authority references or challenges")
    for invariant in ("C06 owner ceiling strict page, revision, capability, expiry and receipt decoding",
                      "C06 owner ceiling bounded issue and responsive MFA",
                      "C06 owner ceiling terminal withdrawal and focus recovery",
                      "C06 owner ceiling invalid empty flags, cancellation and denial never retry",
                      "C06 owner ceiling next page uses only server cursor and can restart",
                      "C06 owner ceiling editor hidden when ",
                      "owner-ceiling-catalog-","owner-ceiling-review-","owner-ceiling-mfa-","owner-ceiling-success-",
                      "owner-ceiling-withdraw-success-390","owner-ceiling-denial-390"):
        need(invariant in owner_spec,"ceiling UI coverage missing "+invariant)
    for path in ("frontend/src/app/pages/owner-ceiling-editor.component.ts","frontend/src/app/pages/owner-ceiling-editor.component.html"):
        need(path in workflow,"owner ceiling editor changes must trigger CI")
    need('name="assign" [disabled]' in ceiling_template and 'name="revoke" [disabled]' in ceiling_template and
         '[checked]' not in ceiling_template and "Ninguna se activa por defecto." in ceiling_template and
         "C06 owner ceiling does not preselect power and disables unapproved faculty" in owner_spec,
         "owner ceiling editor requires deliberate least-privilege selection")
    need("this.explainInvalidSelection()" in ceiling_editor and "this.selectionFeedback()?.nativeElement.focus()" in ceiling_editor and
         "this.selectionError.set('')" in ceiling_editor and
         'role="alert" tabindex="-1"' in ceiling_template and
         'id="owner-ceiling-selection-error"' in ceiling_template and
         'owner-ceiling-mfa-summary' in ceiling_template and
         "locator('.delegation-review__summary')).toHaveCount(1)" in owner_spec and
         owner_spec.count("locator('#owner-ceiling-selection-error')).toBeFocused()")==2 and
         "owner-ceiling-selection-required-390" in owner_spec and
         "owner-ceiling-narrow-selection-required-390" in owner_spec and
         '#selectionActions class="owner-ceiling-actions"' in ceiling_template and
         "bounds.height<=content.clientHeight" in ceiling_editor and "content.scrollTop+=delta" in ceiling_editor and
         owner_spec.count("await expectCeilingSelectionActionInsideContent(page);")==2 and
         "La vigencia se ajusta al máximo autorizado: {{ date(choice.expiresAtUtc) }}" in ceiling_template and
         "Usa un código nuevo de tu autenticador antes de {{ date(proof.expiresAtUtc) }}" in ceiling_template,
         "ceiling editor must keep focused validation and next action visible, and a single compact MFA summary")
    need('[class.owner-ceiling-review--selection]="step() === 1"' in ceiling_template and
         'delegation-review__summary owner-ceiling-scope' in ceiling_template and
         'grid-template-columns:repeat(3,minmax(0,1fr))' in ceiling_editor and
         'grid-template-columns:minmax(0,1.15fr) minmax(0,.85fr)' in ceiling_editor and
         'class="owner-ceiling-duration"' in ceiling_template and
         'if(viewport.width>=768)' in owner_spec and
         'await expect.poll(actionFullyVisible).toBe(true)' in owner_spec and
         'grid-template-columns:repeat(2,minmax(0,1fr))' in ceiling_editor and
         "owner-ceiling-selection-'+viewport.width" in owner_spec and
         "for(const id of [offer.branchId,offer.resourceId,offer.membershipId])" in owner_spec and
         "await expect(prepareAction).toBeFocused()" in owner_spec and
         "button.x+button.width<=frame.x+frame.width+1&&button.y+button.height<=frame.y+frame.height+1" in owner_spec,
         "owner ceiling selection must preserve exact scope and fully keyboard-reachable action")
    need('class="cs-modal-density-compact"' in ceiling_template and
         'const reviewed=[' in owner_spec and
         'element.scrollTop))===0' in owner_spec and
         'close.width>=43&&close.height>=43' in owner_spec and
         'Conceder estas facultades no otorga acceso directo' in owner_spec,
         "compact owner ceiling variant must preserve initial full review and accessible dismissal")
    need('class="cs-modal-density-compact"' in template and
         '[class.delegation-review--initial]="step() === 1"' in template and
         'const delegationReviewFields=[' in owner_spec and
         'await expect(prepare).toBeFocused()' in owner_spec and
         'reviewContent.evaluate(element=>element.scrollTop))===0' in owner_spec,
         "delegation compact review must preserve exact scope, initial desktop geometry and keyboard action")
    need(git("grep","-l","cs-modal-density-compact","HEAD","--","frontend/src/app").splitlines()==[
         "HEAD:frontend/src/app/pages/delegation-editor.component.html",
         "HEAD:frontend/src/app/pages/owner-ceiling-editor.component.html",
         "HEAD:frontend/src/app/ui/institutional-modal/institutional-modal.component.css"],
         "compact wizard variant unexpectedly activated elsewhere")
    root_policy=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06RootGovernancePolicy.cs").read_text(encoding="utf-8")
    root_contracts=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/RootGovernanceContracts.cs").read_text(encoding="utf-8")
    for invariant in ("a.Actor==b.Actor","a.AuthorityId==b.AuthorityId","p.ProofId==r.ProofId",
                      "p.SessionId==r.SessionId","p.FactorId==r.FactorId",
                      "a.Actor==i.Owner","p.Intent!=i","p.AuthorityRevision!=a.Revision",
                      "p.ConsumedAtUtc-p.IssuedAtUtc>TimeSpan.FromMinutes(5)",
                      "MaximumProposalLifetime=TimeSpan.FromMinutes(5)",
                      "i.DeadlineUtc-p.ConsumedAtUtc>MaximumProposalLifetime",
                      "e.NowUtc>=i.DeadlineUtc",
                      "r.ConsumedAtUtc!=now","r.IssuedAtUtc<p.ConsumedAtUtc","e.RequestAlreadyFinalized",
                      "i.PolicyRevision!=e.CurrentPolicyRevision","target!=e.ExistingByReference",
                      "target!=e.ExistingByScope","return target with {Revision=2,WithdrawnAtUtc=now}",
                      "e.ExistingByReference is not null||e.ExistingByScope is not null",
                      "t.CatalogRevision!=live.CatalogRevision","source.MatchingGrantCount!=1",
                      "source.GrantId!=t.SourceGrantId","t.UntilUtc>source.UntilUtc",
                      "t.MayAssign,t.MayRevoke,now,t.UntilUtc,null"):
        need(invariant in root_policy,"root governance boundary missing "+invariant)
    for invariant in ("independent exact issue without backdating","same actor cannot ratify own proposal",
                      "owner cannot approve own root","resource owner cannot ratify own scope",
                      "proof cannot be consumed twice","independent sessions required","independent factors required",
                      "expired proposal MFA proof","issue accepts exact maximum proposal window before deadline",
                      "issue rejects overlong deadline even with prompt ratification",
                      "stale proposal cannot be ratified with freshly consumed second proof",
                      "proposal window is exclusive at the deadline",
                      "withdrawal accepts exact maximum proposal window before deadline",
                      "withdrawal rejects overlong deadline even with prompt ratification",
                      "scope cannot be reused","commercial suspension",
                      "ambiguous direct sources","independent terminal withdrawal of expired root without live source",
                      "terminal cannot replay","withdrawal never uses live private-read source"):
        need(invariant in root_contracts,"root governance test missing "+invariant)
    need("RootGovernanceContracts.Run(Check,identity,scope);" in owner_runner and
         "using MySql" not in root_policy and "HttpContext" not in root_policy,
         "root governance must be domain-only and exercised by .NET runner")
    root_sources=(ROOT/"database/migrations/038_c06_root_governance_sources.sql").read_text(encoding="utf-8")
    root_sources_down=(ROOT/"database/migrations/038_c06_root_governance_sources.down.sql").read_text(encoding="utf-8")
    root_sources_fixture=(ROOT/"database/tests/c06_11_root_governance_sources_fixture.sh").read_text(encoding="utf-8")
    for invariant in ("UNIQUE KEY uq_c06_rfi_secret(seed_commitment)","uq_c06_rab_current_account(operator_id,account_revision)",
                      "a.action_code='platform/mailbox/confirm' AND a.allowed=1","a.created_at_utc>=o.contact_changed_at_utc",
                      "NEW.seed_cipher_sha256=UNHEX(SHA2(o.protected_seed,256))",
                      "b.contact_cipher_sha256=UNHEX(SHA2(o.protected_contact,256))",
                      "o.conflict_login_hmac<>owner.login_lookup_hmac","o.conflict_login_hmac<>subject.login_lookup_hmac",
                      "REFERENCES c06_root_actor_binding(operator_id,factor_id,factor_revision,account_revision)",
                      "REFERENCES c06_delegation_ceiling(tenant_id,actor_membership_id,branch_id,resource_id,action_id)",
                      "trg_c06_rfi_no_delete","trg_c06_rab_no_delete","trg_c06_rga_no_delete",
                      "OLD.revision<>1 OR NEW.revision<>2"):
        need(invariant in root_sources,"root governance source boundary missing "+invariant)
    need("GRANT " not in root_sources and "INSERT INTO c06_root_" not in root_sources and
         "SIGNAL SQLSTATE '45000'" in root_sources_down and
         "C06_ROOT_GOVERNANCE_SOURCE_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         "bash -n database/tests/c06_11_root_governance_sources_fixture.sh" in workflow,
         "root sources must stay empty, privilege-isolated and exercised by CI")
    for invariant in ("shared factor commitment rejected","foreign mailbox proof rejected","old confirmation cannot bind changed contact",
                      "changed encrypted factor denied even without revision change","cross-plane owner login conflict denied",
                      "terminal authority cannot revive","terminal factor cannot revive","ERROR 1142 ",
                      "populated rollback preserves source history","no private read grant created"):
        need(invariant in root_sources_fixture,"root source test missing "+invariant)
    root_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceSources.cs").read_text(encoding="utf-8")
    root_reader_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/RootGovernanceSourcesFixture.cs").read_text(encoding="utf-8")
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable","HMACSHA256.HashData(key,message)",
                      "CRECISOL/C06/root-factor/v1","CryptographicOperations.FixedTimeEquals(expected,serverComputedFactorCommitment.Span)",
                      "au.tenant_id=@t AND au.authority_id=@id AND au.approval_ref=@approval",
                      "au.command_code=@command AND au.stage_code=@stage AND au.policy_revision=@policy",
                      "o.security_revision=b.account_revision","f.retired_at_utc IS NULL",
                      "o.conflict_login_hmac<>historical.login_lookup_hmac","(@command=2 OR r.owner_account_id=@historical)",
                      "LIMIT 2 FOR SHARE","return await rows.ReadAsync(ct)?null:result"):
        need(invariant in root_reader,"root governance reader boundary missing "+invariant)
    need("INSERT INTO" not in root_reader and "UPDATE " not in root_reader and "CommitAsync" not in root_reader and
         "C06_ROOT_GOVERNANCE_SOURCE_TESTS=1 C06_ROOT_GOVERNANCE_READER_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         "run_root_reader current" in root_sources_fixture and "run_root_reader stale" in root_sources_fixture and
         "run_root_reader retired" in root_sources_fixture,
         "root reader must be read-only and exercised under actual MySQL")
    need("UPDATE c05_platform_identity_audit" not in root_sources_fixture and
         "reject_root_binding" in root_sources_fixture and
         "C06 root actor provenance denied" in root_sources_fixture and
         "denied mailbox event is not proof" in root_sources_fixture and
         "mailbox request is not confirmation" in root_sources_fixture and
         "historical mailbox event predates contact" in root_sources_fixture and
         "missing mailbox event denied" in root_sources_fixture and
         "all rejected bindings leave sources empty" in root_sources_fixture,
         "mailbox negatives must fail at the candidate binding trigger, not historical immutable audit")
    for phase in ("authority-withdrawn","stale","rebound","binding-withdrawn","retired"):
        need("run_root_reader "+phase in root_sources_fixture and
             '"'+phase+'"' in root_reader_tests,"isolated authority lifecycle test missing "+phase)
    for invariant in ("weak isolation rejected","wrong actual factor commitment denied","foreign tenant cannot borrow owner authority",
                      "resource owner substitution denied","completed transaction rejected","root reader cannot inspect private content",
                      "issuance source cannot withdraw","withdrawal source cannot issue","withdrawal stage cannot be substituted",
                      "historical owner login conflict denied independently of current owner",
                      "authority withdrawal alone denies only the exact tenant and command",
                      "new explicit authority can bind the current revision without reviving history",
                      "binding withdrawal alone denies current authority",
                      "retirement alone denies otherwise-current ratifier and binding"):
        need(invariant in root_reader_tests,"root reader test missing "+invariant)
    root_intent=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/C06RootIntentCommitment.cs").read_text(encoding="utf-8")
    root_intent_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/RootIntentCommitmentContracts.cs").read_text(encoding="utf-8")
    root_intent_project=(ROOT/"backend/tests/Crecisol.C06Delegation.ContractsTests/Crecisol.C06Delegation.ContractsTests.csproj").read_text(encoding="utf-8")
    for invariant in ('"CRECISOL/C06/root-intent/v1"u8',"HMACSHA256.HashData(intentKey",
                      "intentKey.Length!=32","writer.Write(i.PolicyRevision)","Time(i.DeadlineUtc)",
                      "G(i.RequestId);Scope(i.Scope)","G(i.Owner.Value);G(i.OwnerMembershipId);G(i.RootReference)",
                      "writer.Write(t.CatalogRevision)","G(t.SourceGrantId);writer.Write(t.SourceGrantRevision)",
                      "G(t.ResourceOwner.Value);writer.Write(t.MayAssign);writer.Write(t.MayRevoke)",
                      "G(r.Reference);writer.Write(r.Revision);Scope(c.Scope);G(c.Actor.Value)",
                      "G(r.ResourceOwner.Value);Time(r.RecordedAtUtc);OptionalTime(r.WithdrawnAtUtc)",
                      "CryptographicOperations.ZeroMemory(stream.GetBuffer())"):
        need(invariant in root_intent,"root intent binding missing "+invariant)
    need("using MySql" not in root_intent and "HttpContext" not in root_intent and
         "RootIntentCommitmentContracts.Run(Check);" in owner_runner and
         '<Compile Include="../../src/Crecisol.Infrastructure/Authorization/C06RootIntentCommitment.cs"' in root_intent_project and
         "backend/src/Crecisol.Infrastructure/Authorization/C06RootIntentCommitment.cs" in workflow and "backend/tests/Crecisol.C06Delegation.ContractsTests/RootIntentCommitmentContracts.cs" in workflow,
         "root intent commitment must remain isolated and exercised in contracts")
    for invariant in ("91EFDDB7D0442F60E1E9ACC2A54DB17835F6D77A3D77F178D57C331700A1F5D7",
                      "C16C4AFC8AF6F5B5965EA09D5D0760B0A2BDBFC732B2E4EAC8A9FD943B15F673",
                      "deadline microsecond","historic source revision","historic owner mismatch",
                      "mixed shape","terminal historic root","dedicated key binding"):
        need(invariant in root_intent_tests,"root intent independent contract missing "+invariant)
    policy_sql=(ROOT/"database/migrations/039_c06_root_policy_revision.sql").read_text(encoding="utf-8")
    policy_down=(ROOT/"database/migrations/039_c06_root_policy_revision.down.sql").read_text(encoding="utf-8")
    policy_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootPolicySource.cs").read_text(encoding="utf-8")
    policy_fixture=(ROOT/"database/tests/c06_11_root_policy_fixture.sh").read_text(encoding="utf-8")
    policy_tests=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/RootPolicySourceFixture.cs").read_text(encoding="utf-8")
    for invariant in ("PRIMARY KEY(tenant_id,revision)","UNIQUE KEY uq_c06_rpr_approval(tenant_id,approval_ref)",
                      "policy_schema=1","issue_enabled IN(0,1) AND withdrawal_enabled IN(0,1)",
                      "WHERE tenant_id=NEW.tenant_id FOR UPDATE","NEW.revision<>prior_revision+1",
                      "NEW.recorded_at_utc<prior_recorded","trg_c06_rpr_no_update","trg_c06_rpr_no_delete"):
        need(invariant in policy_sql,"root policy storage missing "+invariant)
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable",
                      "WHERE tenant_id=@tenant FOR SHARE","ORDER BY revision DESC LIMIT 1 FOR SHARE",
                      "revision!=expectedRevision","dbNow>=until","command==C06RootGovernanceCommand.Issue?issue:withdraw"):
        need(invariant in policy_reader,"root policy reader boundary missing "+invariant)
    need("GRANT " not in policy_sql and "INSERT INTO c06_root_policy_revision" not in policy_sql and
         "SIGNAL SQLSTATE '45000'" in policy_down and "UPDATE " not in policy_reader and
         "INSERT INTO" not in policy_reader and "CommitAsync" not in policy_reader and
         "bash -n database/tests/c06_11_root_policy_fixture.sh" in workflow and
         "C06_ROOT_POLICY_SOURCE_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         "C06_ROOT_POLICY_SOURCE_TESTS=1 C06_ROOT_POLICY_READER_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "root policy must be empty, read-only, isolated and exercised in real MySQL")
    for invariant in ("superseded revision never revives","disabled issuance denied",
                      "separate terminal withdrawal policy remains available","no fallback to previous withdrawal policy",
                      "expired latest denies both commands","closed latest denies both commands"):
        need(invariant in policy_tests,"root policy reader test missing "+invariant)
    for invariant in ("policy revision gap denied","policy cannot backdate successor","exactly one concurrent policy successor",
                      "populated policy rollback preserves history","other tenant policy unchanged","ERROR 1142 "):
        need(invariant in policy_fixture,"root policy SQL test missing "+invariant)
    for invariant in ("ReadPolicyBoundAuthorityAsync","new MySqlC06RootPolicySource(connection,transaction)",
                      ".ReadCurrentAsync(scope.Tenant,intent.Command,intent.PolicyRevision,now,ct)",
                      "intent.DeadlineUtc>policy.UntilUtc","source.Authority.FromUtc<policy.RecordedAtUtc",
                      "source.Authority.PolicyRevision!=policy.Revision"):
        need(invariant in root_reader,"policy-bound authority missing "+invariant)
    need(root_reader.index(".ReadCurrentAsync(scope.Tenant,intent.Command,intent.PolicyRevision,now,ct)") <
         root_reader.index("var source=await ReadAuthorityAsync(intent,stage"),
         "current policy must be locked before raw authority")
    for invariant in ("missing foreign policy denies otherwise valid authority",
                      "later foreign policy cannot activate pre-recorded authority",
                      "superseded policy denies existing proposer","policy cannot substitute actual factor",
                      "deadline cannot outlive current policy epoch",
                      "current policy disables even newly recorded issuance source",
                      "explicit new terminal-only authority remains available"):
        need(invariant in root_reader_tests,"policy-bound authority test missing "+invariant)
    need("C06_ROOT_GOVERNANCE_SOURCE_TESTS=1 C06_ROOT_GOVERNANCE_READER_TESTS=1 C06_ROOT_GOVERNANCE_POLICY_BOUND_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow and
         "run_root_reader policy-bound-initial" in root_sources_fixture and
         "run_root_reader policy-bound-late" in root_sources_fixture and
         "run_root_reader policy-bound-superseded" in root_sources_fixture,
         "policy-bound 038/039 fixture must execute on real MySQL")
    proof_sql=(ROOT/"database/migrations/040_c06_root_mfa_evidence.sql").read_text(encoding="utf-8")
    proof_down=(ROOT/"database/migrations/040_c06_root_mfa_evidence.down.sql").read_text(encoding="utf-8")
    for invariant in ("PRIMARY KEY(tenant_id,request_id,stage_code)",
                      "UNIQUE KEY uq_c06_rmp_operator_step(operator_id,accepted_step)",
                      "c.intent_digest=NEW.intent_digest","c.operator_id<>NEW.operator_id",
                      "c.factor_id<>NEW.factor_id","c.session_id<>NEW.session_id",
                      "o.last_totp_step=NEW.accepted_step","s.auth_method='TOTP'",
                      "c.deadline_utc>UTC_TIMESTAMP(6)","trg_c06_rmp_no_update","trg_c06_rmp_no_delete",
                      "trg_c06_rmc_no_update","trg_c06_rmc_no_delete"):
        need(invariant in proof_sql,"root MFA persistence boundary missing "+invariant)
    need("GRANT " not in proof_sql and "ALTER TABLE " not in proof_sql and
         "INSERT INTO c06_root_mfa_" not in proof_sql and
         "C06 root MFA history not empty; preserve evidence" in proof_down,
         "root MFA storage must be empty and preserve history; no runtime activation")
    root_mfa=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootMfaProofLedger.cs").read_text(encoding="utf-8")
    root_mfa_test=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/RootMfaProofFixture.cs").read_text(encoding="utf-8")
    root_mfa_fixture=(ROOT/"database/tests/c06_11_root_mfa_proof_fixture.sh").read_text(encoding="utf-8")
    root_phase_runner=(ROOT/"backend/tests/Crecisol.C06Delegation.MySqlTests/Program.cs").read_text(encoding="utf-8")
    phase_guard=re.search(r'if\(phase is not \(([^)]+)\)\)throw new InvalidOperationException\("Unknown root MFA fixture phase\."\);',root_mfa_test)
    need(phase_guard is not None,"root MFA fixture must own an exact phase allowlist")
    root_phases=set(re.findall(r'"([a-z-]+)"',phase_guard.group(1)))
    shell_phases=set(re.findall(r"(?m)^\s*run_mfa ([a-z-]+)\s*$",root_mfa_fixture))
    need(root_phases==shell_phases=={"consume","revoked","proposer-withdrawn","identity-conflict",
                                    "terminal-prepare","terminal-issue","terminal-withdraw"},
         "root MFA entrypoint phases must match every actual shell scenario")
    need('if(Environment.GetEnvironmentVariable("C06_ROOT_MFA_PROOF_PHASE") is { } rootMfaPhase)' in root_phase_runner and
         "await RootMfaProofFixture.Run(rootMfaPhase);" in root_phase_runner and
         root_phase_runner.index("await RootMfaProofFixture.Run(rootMfaPhase);")<root_phase_runner.index('C06_DELEGATION_TEST_DSN') and
         root_mfa_test.index("Unknown root MFA fixture phase.")<root_mfa_test.index('C06_ROOT_MFA_PROOF_DSN') and
         "run_mfa invalid-phase" in root_mfa_fixture and
         "unknown root MFA phase denied before database dispatch" in root_mfa_fixture,
         "root MFA dispatch must reject unknown phases before selecting any disposable database")
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable",
                      "s.token_hmac=@token","s.auth_method='TOTP'","s.security_revision=o.security_revision",
                      "ReadPolicyBoundAuthorityAsync","C06RootFactorCommitment.Compute",
                      "C06RootIntentCommitment.Compute","CryptographicOperations.FixedTimeEquals(expected,digest)",
                      "reserveAttempt(s.Actor,ct)","crypto.VerifyTotp(bound.Seed,code,now,s.PreviousStep,out var step)",
                      "last_totp_step IS NULL OR last_totp_step<@step","INSERT INTO c06_root_mfa_proof",
                      "await transaction.RollbackAsync(CancellationToken.None)"):
        need(invariant in root_mfa,"root MFA adapter boundary missing "+invariant)
    need(root_mfa.index("reserveAttempt(s.Actor,ct)")<root_mfa.index("crypto.VerifyTotp(bound.Seed") and
         root_mfa.index("UPDATE c05_platform_operator SET last_totp_step")<root_mfa.index("INSERT INTO c06_root_mfa_proof") and
         "CommitAsync(" not in root_mfa and "c06_owner_root_ceiling" not in root_mfa and
         "HttpContext" not in root_mfa and "C06_ROOT_MFA_PROOF_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "proof adapter may not commit or activate root authority")
    for invariant in ("new OperationalIdentityCrypto(","TotpSha1Verifier.ComputeCode",
                      "rollback reverts proof and global counter together","consumed challenge cannot replay",
                      "C05 accepted step cannot replay on new root request","changed exact intent commitment denied",
                      "ratifier rolled back until exact root finalizer exists","revoked current ratifier session denied",
                      "C05 accepted step cannot replay across authorized tenants",
                      "ratifier cannot consume without transactional finalizer",
                      "withdrawn proposer authority denies prepared ratification"):
        need(invariant in root_mfa_test,"root MFA real integration test missing "+invariant)
    for invariant in ("ReadConsumedProposal(intent,digest","proposal.Proof.ConsumedAtUtc>issued",
                      "p.Proof.FactorId!=r.Bound.Source.Authority.FactorId",
                      "finalizeRatification!(evidence,ct)","stage==C06RootGovernanceStage.Ratify)!=(finalizeRatification is not null)"):
        need(invariant in root_mfa,"root ratification finalizer or current proposal boundary missing "+invariant)
    need(root_mfa.count("!await Independent(proposal,bound,ct)")==2 and
         "proposer.conflict_login_hmac<>ratifier.conflict_login_hmac" in root_mfa and
         "shared canonical login identity denies prepared ratification" in root_mfa_test and
         "run_mfa identity-conflict" in root_mfa_fixture,
         "root ratification must reject shared canonical login identity")
    for invariant in ("o.conflict_login_hmac<>ratifier.conflict_login_hmac",
                      "proposer.conflict_login_hmac<>ratifier.conflict_login_hmac",
                      "pa.withdrawn_at_utc IS NULL","pb.withdrawn_at_utc IS NULL",
                      "proposer.security_revision=pc.account_revision",
                      "C06 root ratification independence denied"):
        need(invariant in proof_sql,"root MFA SQL independence boundary missing "+invariant)
    for invariant in ('SQL ratification oracle positive control before rollback',
                      'reject_root_ratification "shared canonical login after preparation"',
                      'reject_root_ratification "withdrawn proposer after preparation"',
                      'SQL oracle leaves ratifier proof absent','SQL oracle leaves ratifier counter unchanged'):
        need(invariant in root_mfa_fixture,"root MFA SQL independent oracle missing "+invariant)
    for invariant in ("independent operator quotas persist despite rollback","root proof writer privilege denied",
                      "populated rollback preserves root MFA history","root proof creates no private grant"):
        need(invariant in root_mfa_fixture,"root MFA SQL oracle missing "+invariant)
    terminal_sql=(ROOT/"database/migrations/041_c06_root_governance_event.sql").read_text(encoding="utf-8")
    terminal_down=(ROOT/"database/migrations/041_c06_root_governance_event.down.sql").read_text(encoding="utf-8")
    terminal_writer=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceWriter.cs").read_text(encoding="utf-8")
    for invariant in ("PRIMARY KEY(tenant_id,request_id)","uq_c06_rge_transition",
                      "fk_c06_rge_proposal","fk_c06_rge_ratification",
                      "proposer.conflict_login_hmac<>ratifier.conflict_login_hmac",
                      "INSERT INTO c06_owner_root_ceiling","UPDATE c06_owner_root_ceiling SET revision=2",
                      "revision=1 AND revoked_at_utc IS NULL","ROW_COUNT()<>1",
                      "trg_c06_rge_no_update","trg_c06_rge_no_delete"):
        need(invariant in terminal_sql,"root terminal SQL boundary missing "+invariant)
    need("GRANT " not in terminal_sql and "INSERT INTO c06_root_governance_event" not in terminal_sql
         and "C06 root terminal history not empty; preserve evidence" in terminal_down,
         "terminal event must start empty, preserve history and grant nothing")
    for invariant in ("transaction.IsolationLevel!=IsolationLevel.Serializable",
                      "new MySqlC06RootMfaProofLedger(connection,transaction",
                      "C06RootGovernancePolicy.Decide(evidence)","ReadRootAsync(i,true,ct)",
                      "ReadRootAsync(i,false,ct)","MatchingGrantCount=count",
                      "INSERT INTO c06_root_governance_event","actual==decision&&exact==decision"):
        need(invariant in terminal_writer,"root terminal writer boundary missing "+invariant)
    need("CommitAsync(" not in terminal_writer and "HttpContext" not in terminal_writer and
         "INSERT INTO c06_owner_root_ceiling" not in terminal_writer and
         "UPDATE c06_owner_root_ceiling" not in terminal_writer and
         "C06_ROOT_MFA_PROOF_TESTS=1 C06_ROOT_TERMINAL_TESTS=1 bash database/tests/c06_11_delegated_role_mysql.sh" in workflow,
         "terminal writer must use MFA finalizer and one event insert; no independent commit or direct 034 mutation")
    for invariant in ("terminal rollback preserves root event proof and global ratifier counter",
                      "terminal root event proof and global counter commit atomically",
                      "terminal withdrawal commits despite revoked source",
                      "terminal replay cannot mutate root or append a second event"):
        need(invariant in root_mfa_test,"terminal integration oracle missing "+invariant)
    for invariant in ("root terminal direct mutation privilege denied",
                      "populated terminal rollback preserves history","terminal operations cannot affect colliding tenant"):
        need(invariant in root_mfa_fixture,"terminal SQL fixture oracle missing "+invariant)
    for invariant in ("proposer.security_revision=pc.account_revision",
                      "ratifier.security_revision=rc.account_revision",
                      "ratifier.last_totp_step=rp.accepted_step",
                      "pb.withdrawn_at_utc IS NULL AND rb.withdrawn_at_utc IS NULL",
                      "pf.retired_at_utc IS NULL AND rf.retired_at_utc IS NULL",
                      "pm.action_code='platform/mailbox/confirm'",
                      "ratifier.conflict_login_hmac NOT IN(owner.login_lookup_hmac,subject.login_lookup_hmac,historical.login_lookup_hmac)",
                      "rs.revoked_at_utc IS NULL AND rs.auth_method='TOTP'",
                      "pa.approval_ref=pc.approval_ref AND ra.approval_ref=rc.approval_ref"):
        need(invariant in terminal_sql,"terminal current source boundary missing "+invariant)
    for invariant in ("run_mfa terminal-prepare","SQL terminal oracle positive control before rollback",
                      "retired proposer factor after proof","withdrawn ratifier binding after proof",
                      "revoked ratifier session after proof","ratifier conflicts with resource owner after proof",
                      "SQL terminal oracle rolls back event root and ratifier proof","SQL terminal oracle rolls back ratifier counter"):
        need(invariant in root_mfa_fixture,"terminal stale source oracle missing "+invariant)
    need("terminal writer resumes exact previously consumed proposal" in root_mfa_test and
         "terminal SQL oracle starts with real proposal and prepared ratifier only" in root_mfa_test,
         "terminal SQL oracle must preserve exact pre-existing real proposal")
    root_flow=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootGovernanceFlow.cs").read_text(encoding="utf-8")
    for invariant in ("BeginTransactionAsync(IsolationLevel.Serializable,ct)",
                      "ResolveAuthorityAsync(db,tx,i,stage,sessionHash,ct)",
                      "au.tenant_id=@tenant","au.owner_membership_id=@membership",
                      "au.branch_id=@branch","au.resource_id=@resource","au.stage_code=@stage",
                      "s.token_hmac=@token","LIMIT 2 FOR UPDATE OF o FOR SHARE OF s,au",
                      "return await rows.ReadAsync(ct)?null:reference",
                      "new MySqlC06RootGovernanceWriter(db,tx",
                      ".RatifyAsync(i,reference,challengeId,sessionHash,code,ct)",
                      "await tx.RollbackAsync(CancellationToken.None)",
                      'cfg.UserID!="c06_root_mfa_test"'):
        need(invariant in root_flow,"root composition boundary missing "+invariant)
    need(root_flow.count("CommitAsync(")==1 and
         root_flow.index(".RatifyAsync(i,reference")<root_flow.index("await tx.CommitAsync(ct)") and
         "HttpContext" not in root_flow and "INSERT INTO" not in root_flow and "UPDATE c06_" not in root_flow,
         "root composition must commit exactly once after the terminal writer, without direct root mutation")
    for invariant in ("root flow rejects unknown operation",
                      "root flow rejects ratifier acting as proposer",
                      "root flow rejects ratification before proposal",
                      "root flow rejects challenge on prepare",
                      "root flow rejects proposer acting as ratifier",
                      "root flow denies unknown approved request",
                      "root flow denies cancelled approved request",
                      "root flow denies fabricated bearer",
                      "root flow denies tenant realm",
                      "root flow rejects client authority selector",
                      "C06RootFlowOperation.ConfirmRatification"):
        need(invariant in root_mfa_test,"root composition integration oracle missing "+invariant)
    approved_request=(ROOT/"backend/src/Crecisol.Infrastructure/Authorization/MySqlC06RootApprovedRequestSource.cs").read_text(encoding="utf-8")
    approved_sql=(ROOT/"database/migrations/053_c06_root_approved_request.sql").read_text(encoding="utf-8")
    approved_down=(ROOT/"database/migrations/053_c06_root_approved_request.down.sql").read_text(encoding="utf-8")
    operational_root=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.RootGovernance.cs").read_text(encoding="utf-8")
    for invariant in ("PRIMARY KEY(request_id)","uq_c06_rar_tenant_request","fk_c06_rar_policy",
                      "fk_c06_rar_scope","trg_c06_rar_no_update","trg_c06_rar_no_delete",
                      "trg_c06_rac_no_update","trg_c06_rac_no_delete","FOR UPDATE",
                      "PRECEDES trg_c06_rmc_insert","PRECEDES trg_c06_rmp_insert","PRECEDES trg_c06_rge_apply",
                      "r.root_valid_until_utc=NEW.root_valid_until_utc","r.expected_revision+1=NEW.root_revision",
                      "cancelled_request IS NOT NULL","C06 root approved request required"):
        need(invariant in approved_sql,"approved root request SQL boundary missing "+invariant)
    need("GRANT " not in approved_sql.replace("GRANT statements","permission statements") and
         "C06 root approved request history not empty; preserve evidence" in approved_down,
         "approved request schema cannot grant privileges or drop history")
    # A missing client delimiter would concatenate adjacent trigger definitions.
    # Verify each definition is its own complete statement, not just that a
    # trigger name or an END marker appears somewhere in the migration.
    approved_trigger_names=["trg_c06_rar_insert","trg_c06_rar_no_update","trg_c06_rar_no_delete","trg_c06_rac_insert","trg_c06_rac_no_update","trg_c06_rac_no_delete","trg_c06_rmc_approved","trg_c06_rmp_approved","trg_c06_rge_approved"]
    approved_sections=approved_sql.split("DELIMITER $$\n")
    need(len(approved_sections)==2,"approved request delimiter start")
    approved_tail=approved_sections[1].split("\nDELIMITER ;")
    need(len(approved_tail)==2 and not approved_tail[1].strip(),"approved request delimiter end")
    approved_statements=approved_tail[0].split("$$")
    need(len(approved_statements)==len(approved_trigger_names)+1 and not approved_statements[-1].strip(),
         "approved request trigger delimiter coverage")
    for statement,name in zip(approved_statements[:-1],approved_trigger_names):
        need(re.findall(r"(?m)^CREATE TRIGGER ([a-z0-9_]+)\s",statement)==[name]
             and re.search(r"\bEND\s*$",statement) is not None,
             "approved request malformed trigger statement "+name)
    for marker in ("approved request exact trigger inventory","approved request rollback removes every added trigger",
                   "approved request reapplication restores every added trigger"):
        need(marker in root_mfa_fixture,"approved request migration oracle missing "+marker)
    for invariant in ("SQL approved root terms enforced","SQL approved request cancellation enforced",
                      "before-proof before-event",'root_terminal_sql "" "$cancel_statement"',
                      'root_terminal_sql "$cancel_statement"',"C06 cancellation inserted",
                      "cancellation SQL lost literal quotes","cancellation probe rollback ($stage)"):
        need(invariant in root_mfa_fixture,"approved request SQL oracle missing "+invariant)
    for invariant in ("DROP TRIGGER trg_c06_rge_approved","DROP TRIGGER trg_c06_rmp_approved","DROP TRIGGER trg_c06_rmc_approved"):
        need(invariant in approved_down,"approved request rollback missing "+invariant)
    for invariant in ("r.request_id=@request","c.request_id=r.request_id","e.request_id=r.request_id",
                      "transaction.IsolationLevel!=IsolationLevel.Serializable","new C06RootIssueTerms",
                      "new C06OwnerRootApproval","LIMIT 2 FOR SHARE"):
        need(invariant in approved_request,"approved root source boundary missing "+invariant)
    need("ReadAsync(approvedRequestId,ct)" in root_flow and
         "ExecuteAsync(C06RootGovernanceIntent" not in root_flow and
         root_flow.index("ReadAsync(approvedRequestId,ct)")<root_flow.index("ResolveAuthorityAsync(db,tx,i,stage,sessionHash,ct)"),
         "root flow must reconstruct approved intent before resolving the actor")
    for invariant in ('r.Host!="platform-admin.example.test"','r.Fields.Count!=1','r.Fields.Count!=3',
                      'Digest("platform-session",bearer)','PlatformQuota("root-mfa:"',
                      "Unprotect","CreateRootGovernanceLab","CryptographicOperations.FixedTimeEquals"):
        need(invariant in operational_root,"root operational entry boundary missing "+invariant)
    need("CreateRootGovernanceLab" in root_mfa_test and "approved root request history preserved" in root_mfa_fixture and
         "GRANT SELECT ON crecisol_c05.c06_root_approved_request " in root_mfa_fixture,
         "root operational entry must exercise protected read-only approval sources")
    custom_domain=(ROOT/"backend/src/Crecisol.Domain/Authorization/C06ScopedRoleDelegationPolicy.cs").read_text(encoding="utf-8")
    custom_up=(ROOT/"database/migrations/055_c06_custom_role_registry.sql").read_text(encoding="utf-8")
    custom_proof=(ROOT/"database/migrations/056_c06_custom_role_confirmation.sql").read_text(encoding="utf-8")
    custom_reader=(ROOT/"backend/src/Crecisol.Infrastructure/Identity/MySqlOperationalIdentityFlow.DelegatedRead.cs").read_text(encoding="utf-8")
    need(all(x in custom_domain for x in ("C06RegisteredRoleCode.IsValid(e.TargetRoleCode)","code.Length is <16 or >38","tenant-custom-")) and
         all(x in custom_up+custom_proof for x in ("ck_c06_dr_custom_code","ck_c06_ourc_custom_intent","REGEXP_LIKE","BETWEEN 16 AND 38")) and
         "REGEXP_LIKE(SUBSTRING(role.role_code,15)" in custom_reader and
         "C06RegisteredRoleCode.IsCustom(customCode)" in owner_catalog and
         "catalog.Items.Count>1" in admin_http and "custom role retirement commits separately" in role_tests and
         "C06 custom role registration and retirement" in owner_spec,
         "custom registry exact syntax, constrained read, MFA lifecycle and UI evidence required")
    print("PASS C06-11 DELEGATION "+str(len(PATHS))+" isolated paths; bounded owner administration, independent root sources and structured notice; no normative activation")

# Exact reviewed successor edits to files that predate C06-11.
HISTORICAL_EDITS["backend/src/Crecisol.Api/Modules/Identity/OperationalIdentityModule.cs"].append(["                if (fields.Count != expectedFields.Length) return Results.BadRequest();","                if (fields.Count != expectedFields.Length &&\n                    !(ownerAdmin && operation == \"owner/roles/catalog\" && fields.Count == 0)) return Results.BadRequest();\n                if (ownerAdmin && operation == \"owner/roles/catalog\" &&\n                    !C06OwnerAdminHttpContract.IsValidCatalogRequest(fields)) return Results.BadRequest();"])
HISTORICAL_EDITS["frontend/src/app/identity/identity-api.service.ts"].append(["  async ownerRoleCatalog():Promise<readonly OwnerRoleChoice[]>{\n    return decodeOwnerRoleCatalog(await this.ownerRolePost('catalog',{}));\n  }","  async ownerRoleCatalog(roleCode?:string):Promise<readonly OwnerRoleChoice[]>{\n    return decodeOwnerRoleCatalog(await this.ownerRolePost('catalog',roleCode===undefined?{}:{roleCode}),roleCode);\n  }"])

if __name__=="__main__":
    main()
