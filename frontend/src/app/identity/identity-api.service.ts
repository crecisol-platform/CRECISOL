import { canonicalPhotoPixels } from './canonical-photo-pixels';
import { decodeDelegationPage, decodeInspection, decodeDelegationChallenge, decodeDelegationAccepted,
  exactSelection, type DelegationSelection, type DelegationIntent, type DelegationPage,
  type DelegationInspection, type DelegationChallenge } from './delegation-client.model';
import { decodeOwnerRoleCatalog, decodeOwnerRoleReceipt, exactOwnerRoleChoice, type OwnerRoleChoice, decodeOwnerCeilingPage, decodeOwnerCeilingReceipt, exactOwnerCeilingChoice, type OwnerCeilingChoice, type OwnerCeilingPage } from './delegation-client.model';
import { decodePrivacyPage, decodePrivacyReceipt, type PrivacyIntent, type PrivacyPage, type PrivacyReceipt } from './privacy-request-client.model';
import { decodePrivacyNotice, decodeNoticePage, decodeNoticeCandidate, decodeNoticePublicationReceipt,
  type PrivacyNoticeReceipt, type NoticePage, type NoticeCandidate, type NoticePublicationIntent, type NoticeOutcome,
  decodeProfileResolverCandidate, decodeProfileResolverPage, decodeProfileResolverReceipt,
  type ProfileResolverCandidate, type ProfileResolverPage, type ProfileResolverReceipt,
  decodeRectificationCandidate, decodeRectificationPage, decodeRectificationReceipt,
  type RectificationCandidate, type RectificationPage, type RectificationReceipt,
  decodePhotoMinimizationCandidate, decodePhotoMinimizationPage, decodePhotoMinimizationReceipt,
  type PhotoMinimizationCandidate, type PhotoMinimizationPage, type PhotoMinimizationReceipt,
  decodePhotoRestrictionCandidate, decodePhotoRestrictionPage, decodePhotoRestrictionReceipt,
  type PhotoRestrictionCandidate, type PhotoRestrictionPage, type PhotoRestrictionReceipt } from './privacy-notice-client.model';
import { decodeReviewPage, decodeReviewCandidate, decodeReviewReceipt, type ReviewIntent, type ReviewCandidate,
  type ReviewPage, type ReviewReceipt } from './privacy-review-client.model';
import { decodePrivacyProfileAccess, type PrivacyProfileAccess } from './privacy-profile-access-client.model';
import {decodeIdentityMembershipCandidate,decodeIdentityMembershipPage,decodeIdentityMembershipReceipt,
  decodePrivacyIdentityMembershipAccess,type IdentityMembershipCandidate,type IdentityMembershipPage,
  type IdentityMembershipReceipt,type PrivacyIdentityMembershipAccess} from './privacy-notice-client.model';
import { createTotpQr } from './totp-setup-qr';
import { BrowserSessionWindow } from './browser-session-window';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';

export type IdentityState = 'anonymous' | 'challenge' | 'authenticated';

interface NeutralReceipt { readonly accepted: boolean; }
interface LoginReceipt {
  readonly stepUpRequired: boolean;
  readonly challenge?: string;
  readonly sessionToken?: string;
  readonly enrollmentRequired?: boolean;
}
interface MfaReceipt { readonly csrfToken: string; readonly expiresAtUtc: string; readonly idleMinutes: number; readonly recoveryCodes?: readonly string[]; }
/** Only minimal, tenant-authorized, masked applicant data may reach Angular. */
export interface PendingMembershipView {
  readonly id: string;
  readonly requestedAtUtc: string;
  readonly mailboxHint: string;
}

const API = '/api/v1/identity';

/** Same-origin client. The session lives in a Secure HttpOnly cookie; only a session-bound CSRF proof enters JS memory. */
@Injectable({ providedIn: 'root' })
export class IdentityApiService {
  private readonly http = inject(HttpClient);
  private readonly stateValue = signal<IdentityState>('anonymous');
  private challengeValue: string | null = null;
  private csrfValue: string | null = null;
  // Invalidate responses created under an older session or MFA enrollment.
  private sessionRevision = 0;
  private profilePhotoEpoch = 0;
  private assistedRequestRevision = 0;
  private privateRequestRevision = 0;
  private sessionsRequestRevision = 0;
  private passkeysRequestRevision = 0;
  private securityEventsRequestRevision = 0;
  private readonly delegationContextValue = signal(0);
  readonly delegationContext = this.delegationContextValue.asReadonly();
  // A later denial or decision invalidates older pending-approval responses.
  private pendingRequestRevision = 0;
  private enrollmentRevision = 0;
  private pairingRevision = 0;
  private pairingDeadline: { wall: number; monotonic: number } | null = null;
  private pairingTimer: ReturnType<typeof setTimeout> | undefined;
  private pairingCompleting = false;
  readonly idleMinutes = signal(30);
  private activityLastSent = 0;
  private activityInFlight = false;
  private activityRequestRevision = 0;
  private mfaRequest: (() => boolean) | undefined;
  private rotationRequest: (() => boolean) | undefined;
  private logoutInFlight = false;
  private passkeyRegistrationRequest: (() => boolean) | undefined;

  readonly state = this.stateValue.asReadonly();
  readonly restoring = signal(true);
  // Presentation-only notice after server rejection or local expiry; never extends authority.
  readonly sessionEndedNotice = signal(false);

  constructor() {
    if (typeof document !== 'undefined') {
      for (const event of ['pointerdown', 'keydown', 'touchstart', 'wheel'])
        document.addEventListener(event, (action) => {
          if (action.isTrusted) this.onRealActivity();
        }, { passive: true });
    }
    void this.restore();
  }
  private resetActivityRequest(): void {
    ++this.activityRequestRevision;
    this.activityInFlight = false;
  }

  private onRealActivity(): void {
    if (this.state() !== 'authenticated' || this.activityInFlight ||
        Date.now() - this.activityLastSent < 60_000) return;
    this.activityLastSent = Date.now(); this.activityInFlight = true;
    const current = this.captureContext(), request = ++this.activityRequestRevision;
    void this.post('sessions/keepalive', {}).catch((error: unknown) => {
      // Only the current activity request can terminate its browser context.
      if (request === this.activityRequestRevision && current() && error instanceof HttpErrorResponse && error.status === 401) {
        this.clear(); this.sessionEndedNotice.set(true);
      }
    }).finally(() => {
      if (request === this.activityRequestRevision) this.activityInFlight = false;
    });
  }

  private async restore(): Promise<void> {
    const revision = this.sessionRevision;
    try {
      const result = await firstValueFrom(this.http.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>(`${API}/browser/restore`, {}, {
        headers: { 'X-Crecisol-Browser': '1' }
      }).pipe(timeout({ first: 8000 })));
      if (revision !== this.sessionRevision) return;
      this.sessionWindow.establishReceipt(result);
      this.clearReferenceResults();
      this.csrfValue = result.csrfToken;
      this.idleMinutes.set(result.idleMinutes);
      this.activityLastSent = Date.now();
      this.delegationContextValue.update(v => v + 1);
      this.stateValue.set('authenticated');
    } catch { if (revision === this.sessionRevision) this.clear(); }
    finally { if (!this.logoutInFlight) this.restoring.set(false); }
  }
  readonly enrollmentRequired = signal(false);
  readonly enrollmentSecret = signal('');
  readonly enrollmentQr = signal('');
  readonly recoveryCodes = signal<readonly string[]>([]);
  readonly sessions = signal<ReadonlyArray<{ id: string; expiresAtUtc: string; device: string; factor: string; lastSeenAtUtc: string }>>([]);
  readonly privateReference = signal('');
  readonly passkeys = signal<ReadonlyArray<{ id: string; createdAtUtc: string }>>([]);
  readonly terms = signal<{ version: string; hash: string; text: string } | null>(null);
  readonly pairing = signal<{ token: string; fingerprint: string; qr: string } | null>(null);
  private pairingKey: CryptoKey | null = null;
  private pairingNonce = '';
  readonly securityEvents = signal<ReadonlyArray<{ action: string; outcome: number; atUtc: string }>>([]);
  readonly pendingMemberships = signal<readonly PendingMembershipView[]>([]);
  readonly pendingNextCursor = signal<string | null>(null);
  readonly pendingLoaded = signal(false);
  readonly pendingDenied = signal(false);
  readonly assistedReference = signal('');
  readonly profile = signal<{ displayName: string; language: string; timeZone: string } | null>(null);
  readonly photo = signal('');
  // Presentation only. A current, decoded own receipt can suppress a redundant
  // photo action. Never use this hint to grant an operation or persist it.
  private readonly photoRestrictionContext = signal<number | null>(null);
  readonly photoRestrictionKnown = computed(() => this.state() === 'authenticated' &&
    this.photoRestrictionContext() === this.delegationContext());
  rememberOwnPhotoRestriction(context: number): void {
    if (this.state() !== 'authenticated' || context !== this.delegationContext()) return;
    ++this.profilePhotoEpoch; this.photo.set('');
    this.photoRestrictionContext.set(context);
  }
  // A suspended tab must not log out another active tab sharing this HttpOnly cookie.
  // Server expiry/revocation is enforced independently on every API call.
  private readonly sessionWindow = new BrowserSessionWindow(() => {
    this.clear(); this.sessionEndedNotice.set(true);
  });
  private challengeTimer: ReturnType<typeof setTimeout> | undefined;
  private backupCodesTimer: ReturnType<typeof setTimeout> | undefined;
  private backupCodesRevision = 0;

  async requestRegistration(mailbox: string): Promise<void> {
    await firstValueFrom(this.http.post<NeutralReceipt>(`${API}/registration-intents`, {
      mailbox
    }).pipe(timeout({ first: 8000 })));
  }

  async loadTerms(): Promise<void> {
    this.terms.set(await this.post<{ version: string; hash: string; text: string }>('terms', {}, false));
  }

  private discardPairing(): void {
    ++this.pairingRevision;
    if (this.pairingTimer !== undefined) clearTimeout(this.pairingTimer);
    this.pairingTimer = undefined; this.pairingDeadline = null; this.pairingCompleting = false;
    this.pairingKey = null; this.pairingNonce = ''; this.pairing.set(null);
  }
  private pairingCurrent(current: () => boolean, revision: number): boolean {
    if (!current() || revision !== this.pairingRevision) return false;
    const deadline = this.pairingDeadline;
    if (!deadline || Date.now() >= deadline.wall || performance.now() >= deadline.monotonic) {
      this.discardPairing(); return false;
    }
    return true;
  }
  async startPairing(): Promise<void> {
    if (this.state() !== 'anonymous' || this.restoring()) throw new Error('identity_unavailable');
    // Pairing is an authentication attempt, not an extension of an old one.
    this.clear();
    const current = this.captureContext(), revision = this.pairingRevision;
    // A conservative local bound starts before the server creates the request.
    // The server independently decides its actual expiry and authorization.
    this.pairingDeadline = { wall: Date.now() + 120_000, monotonic: performance.now() + 120_000 };
    this.pairingTimer = setTimeout(() => {
      if (current() && revision === this.pairingRevision) this.discardPairing();
    }, 120_000);
    const owns = () => this.pairingCurrent(current, revision);
    try {
      const keys = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify']);
      if (!owns()) return;
      const hex = (bytes: ArrayBuffer): string => Array.from(new Uint8Array(bytes), b => b.toString(16).padStart(2, '0')).join('').toUpperCase();
      const publicKey = hex(await crypto.subtle.exportKey('spki', keys.publicKey));
      if (!owns()) return;
      const signature = hex(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keys.privateKey,
        new TextEncoder().encode('CRECISOL:C05:PAIR:START')));
      if (!owns()) return;
      const result = await this.post<{ token: string; nonce: string; fingerprint: string }>('pairings/start', { publicKey, signature }, false);
      if (!owns()) return;
      const { default: QRCode } = await import('qrcode');
      if (!owns()) return;
      const qr = await QRCode.toDataURL(`${location.origin}/cuenta#pair=${result.token}.${result.fingerprint}`, { width: 320, errorCorrectionLevel: 'M' });
      if (!owns()) return;
      // Publish the private signing key and its corresponding QR atomically.
      this.pairingKey = keys.privateKey; this.pairingNonce = result.nonce;
      this.pairing.set({ token: result.token, fingerprint: result.fingerprint, qr });
    } catch (error) {
      if (!owns()) return;
      this.discardPairing(); throw error;
    }
  }
  async completePairing(): Promise<void> {
    const current = this.captureContext(), revision = this.pairingRevision;
    const request = this.pairing(), key = this.pairingKey, nonce = this.pairingNonce;
    if (this.state() !== 'anonymous' || this.restoring() || !request || !key || !nonce || this.pairingCompleting ||
        !this.pairingCurrent(current, revision)) throw new Error('identity_unavailable');
    const owns = () => this.pairingCurrent(current, revision) && this.pairing() === request;
    this.pairingCompleting = true;
    let result: MfaReceipt;
    try {
      const signature = Array.from(new Uint8Array(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, key,
        new TextEncoder().encode(`CRECISOL:C05:PAIR:${request.token}:${nonce}`))), b => b.toString(16).padStart(2, '0')).join('');
      if (!owns()) return;
      result = await this.post<MfaReceipt>('pairings/complete', { token: request.token, signature }, false);
      if (!owns()) return;
    } catch (error) {
      if (!owns()) return;
      throw error;
    } finally {
      if (owns()) this.pairingCompleting = false;
    }
    if (!owns()) return;
    this.discardPairing();
    this.acceptSession(result);
  }

  async approvePairing(token: string, fingerprint: string, code: string): Promise<void> {
    await this.post('pairings/approve', { token, fingerprint, code, confirmed: 'true' });
  }

  // A delayed operation belongs only to the browser context that initiated it.
  // This is a client-side race guard; server-side authorization is unchanged.
  private captureContext(): () => boolean {
    const revision = this.sessionRevision, context = this.delegationContext();
    const csrf = this.csrfValue, state = this.state(), challenge = this.challengeValue;
    return () => revision === this.sessionRevision && context === this.delegationContext() &&
      csrf === this.csrfValue && state === this.state() && challenge === this.challengeValue;
  }

  async revokeAllSessions(code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('sessions/revoke-all', { code });
    if (current()) this.clear();
  }

  private clearSecurityCollections(): void {
    ++this.sessionsRequestRevision;
    ++this.passkeysRequestRevision;
    ++this.securityEventsRequestRevision;
    this.sessions.set([]);
    this.passkeys.set([]);
    this.securityEvents.set([]);
  }
  async loadSecurityEvents(): Promise<void> {
    const current = this.captureContext(), request = ++this.securityEventsRequestRevision;
    this.securityEvents.set([]);
    const result = await this.post<{ events: Array<{ action: string; outcome: number; atUtc: string }> }>('security/events', {});
    if (current() && request === this.securityEventsRequestRevision && this.state() === 'authenticated') this.securityEvents.set(result.events);
  }

  async reportIncident(token: string): Promise<void> {
    const revision = this.sessionRevision, context = this.delegationContext();
    const csrf = this.csrfValue, state = this.state(), challenge = this.challengeValue;
    await this.post('incidents/report', { token }, false);
    // The neutral report receipt does not prove that a later session was revoked.
    // Clear only the browser context that submitted the report; the server
    // independently enforces actual account/session revocation on every request.
    if (revision === this.sessionRevision && context === this.delegationContext() &&
        csrf === this.csrfValue && state === this.state() && challenge === this.challengeValue) this.clear();
  }

  private clearReferenceResults(): void {
    ++this.assistedRequestRevision;
    ++this.privateRequestRevision;
    this.assistedReference.set('');
    this.privateReference.set('');
  }
  async requestAssisted(mailbox: string): Promise<void> {
    const current = this.captureContext(), request = ++this.assistedRequestRevision;
    this.assistedReference.set('');
    const result = await this.post<{ reference: string }>('assisted/request', { mailbox, automaticMethodsUnavailable: 'true' }, false);
    if (current() && request === this.assistedRequestRevision) this.assistedReference.set(result.reference);
  }
  async completeAssisted(caseId: string, token: string, newPassword: string): Promise<void> {
    const current = this.captureContext();
    await this.post('assisted/complete', { caseId, token, newPassword }, false); if (current()) this.clear();
  }
  async completeAssistedHandoff(caseId: string, shareA: string, shareB: string, newPassword: string): Promise<void> {
    const current = this.captureContext();
    await this.post('assisted/handoff-complete', { caseId, shareA, shareB, newPassword }, false); if (current()) this.clear();
  }
  async recoverWithPasskey(token: string, newPassword: string): Promise<void> {
    const current = this.captureContext();
    await this.post('factor/recover-passkey', { token, newPassword }); if (current()) this.clear();
  }
  async loadProfile(): Promise<void> {
    const current = this.captureContext(), epoch = ++this.profilePhotoEpoch;
    this.profile.set(null); this.photo.set('');
    const result = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});
    if (!current() || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch) return;
    this.profile.set(result);
    if (result.hasPhoto && !this.photoRestrictionKnown()) {
      const image = await this.post<{ png: string; mime: string; width: number; height: number }>('profile/photo', {});
      if (!current() || this.state() !== 'authenticated' || epoch !== this.profilePhotoEpoch || this.photoRestrictionKnown()) return;
      if (image.mime !== 'image/png' || image.width !== 64 || image.height !== 64 || image.png.length > 32768 || !/^[A-Za-z0-9+/=]+$/.test(image.png))
        throw new Error('identity_unavailable');
      this.photo.set('data:image/png;base64,' + image.png);
    }
  }
  async saveProfile(displayName: string, language: string, timeZone: string): Promise<void> {
    const current = this.captureContext();
    await this.post('profile/save', { displayName, language, timeZone });
    if (current()) await this.loadProfile();
  }
  async uploadPhoto(file: File): Promise<void> {
    const sameContext = this.captureContext();
    const current = () => sameContext() && this.state() === 'authenticated' &&
      !!this.csrfValue && !this.photoRestrictionKnown();
    if (!current()) throw new Error('identity_unavailable');
    const pixels = await canonicalPhotoPixels(file);
    if (!current()) throw new Error('identity_unavailable');
    // The authenticated backend still decides every upload independently.
    await this.post('profile/photo-upload', { pixels });
    if (current()) await this.loadProfile();
  }

  async removePhoto(): Promise<void> {
    const current = this.captureContext();
    await this.post('profile/photo-remove', {});
    if (current()) { ++this.profilePhotoEpoch; this.photo.set(''); }
  }

  async acceptTerms(): Promise<void> {
    const terms = this.terms();
    if (!terms) throw new Error('identity_unavailable');
    await this.post('terms/accept', { version: terms.version, hash: terms.hash, accepted: 'true' });
  }

  async issueInvitation(mailbox: string, code: string): Promise<void> {
    await this.post('invitations/issue', { mailbox, code });
  }

  async acceptInvitation(mailbox: string, password: string, code: string, token: string): Promise<void> {
    const terms = this.terms();
    if (!terms) throw new Error('identity_unavailable');
    await this.post('invitations/accept', { mailbox, password, code, token,
      version: terms.version, hash: terms.hash, accepted: 'true' }, false);
  }
  async requestMembership(mailbox: string, password: string, code: string, proofId: string, proofCode: string): Promise<void> {
    const terms = this.terms(); if (!terms) throw new Error('identity_unavailable');
    await this.post('memberships/request', { mailbox, password, code, proofId, proofCode,
      version: terms.version, hash: terms.hash, accepted: 'true' }, false);
  }

  async completeRegistration(proofId: string, code: string, mailbox: string, password: string): Promise<void> {
    if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(proofId) ||
        !/^[0-9a-f]{64}$/i.test(code) || mailbox.length > 254 || password.length < 15 || password.length > 128)
      throw new Error('identity_unavailable');
    try {
      await firstValueFrom(this.http.post<NeutralReceipt>(`${API}/registration-completions`, {
        proofId, code, mailbox, password
      }).pipe(timeout({ first: 8000 })));
    } finally {
      password = '';
    }
  }

  private armChallengeTimeout(): void {
    if (this.challengeTimer !== undefined) clearTimeout(this.challengeTimer);
    const current = this.captureContext();
    this.challengeTimer = setTimeout(() => {
      if (current() && this.state() === 'challenge') this.clear();
    }, 5 * 60_000);
  }

  async beginLogin(mailbox: string, password: string): Promise<void> {
    if (this.logoutInFlight) throw new Error('identity_unavailable');
    // A new authentication attempt discards the preceding local context.
    this.clear();
    const revision = this.sessionRevision;
    let receipt: LoginReceipt;
    try {
      receipt = await this.post<LoginReceipt>('login', { mailbox, password }, false);
    } finally {
      password = '';
    }
    if (revision !== this.sessionRevision) return;
    if (!receipt || !receipt.stepUpRequired || typeof receipt.challenge !== 'string' || !receipt.challenge || receipt.sessionToken) {
      this.clear();
      throw new Error('identity_unavailable');
    }
    this.challengeValue = receipt.challenge;
    this.enrollmentRequired.set(receipt.enrollmentRequired === true);
    this.stateValue.set('challenge');
    this.armChallengeTimeout();
  }

  async verifyMfa(code: string): Promise<void> {
    const current = this.captureContext(), challenge = this.challengeValue;
    if (!challenge || this.state() !== 'challenge' || this.mfaRequest ||
        (this.enrollmentRequired() && (!this.enrollmentSecret() || !this.enrollmentQr())))
      throw new Error('identity_unavailable');
    this.mfaRequest = current;
    try {
      const result = await this.post<MfaReceipt>('mfa/verify', { challenge, code }, false);
      if (!current() || this.mfaRequest !== current) return;
      this.acceptSession(result);
    } finally {
      if (this.mfaRequest === current) this.mfaRequest = undefined;
    }
  }

  private acceptSession(result: MfaReceipt): void {
    try { this.sessionWindow.establishReceipt(result); }
    catch (error) { this.clear(); throw error; }
    this.challengeValue = null;
    if (this.challengeTimer) clearTimeout(this.challengeTimer);
    this.challengeTimer = undefined;
    this.clearReferenceResults();
    this.csrfValue = result.csrfToken;
    this.showRecoveryCodes(result.recoveryCodes ?? []);
    this.enrollmentSecret.set('');
    this.enrollmentQr.set('');
    this.enrollmentRequired.set(false);
    this.delegationContextValue.update(v => v + 1);
    this.stateValue.set('authenticated');
    this.idleMinutes.set(result.idleMinutes);
    this.activityLastSent = Date.now();
  }

  async loginPasskey(): Promise<void> {
    if (this.logoutInFlight) throw new Error('identity_unavailable');
    this.clear();
    const revision = this.sessionRevision;
    const options = await this.post<{ challenge: string; publicKey: PublicKeyCredentialRequestOptionsJSON }>('passkeys/options', {}, false);
    if (revision !== this.sessionRevision) return;
    if (!options || typeof options.challenge !== 'string' || !options.challenge) throw new Error('identity_unavailable');
    const credential = await navigator.credentials.get({
      publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options.publicKey)
    }) as PublicKeyCredential | null;
    if (revision !== this.sessionRevision) return;
    if (!credential) throw new Error('identity_unavailable');
    const result = await this.post<MfaReceipt>('passkeys/login', {
      challenge: options.challenge, response: JSON.stringify(credential.toJSON())
    }, false);
    if (revision !== this.sessionRevision) return;
    this.acceptSession(result);
  }

  async registerPasskey(code: string): Promise<void> {
    const current = this.captureContext();
    if (this.state() !== 'authenticated' || !this.csrfValue || this.passkeyRegistrationRequest?.())
      throw new Error('identity_unavailable');
    this.passkeyRegistrationRequest = current;
    const owns = () => current() && this.passkeyRegistrationRequest === current;
    try {
      const options = await this.post<{ challenge: string; publicKey: PublicKeyCredentialCreationOptionsJSON }>('passkeys/register-options', { code });
      if (!owns() || !options || typeof options.challenge !== 'string' || !options.challenge) throw new Error('identity_unavailable');
      const credential = await navigator.credentials.create({
        publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options.publicKey)
      }) as PublicKeyCredential | null;
      if (!owns() || !credential) throw new Error('identity_unavailable');
      await this.post('passkeys/register', { challenge: options.challenge, response: JSON.stringify(credential.toJSON()) });
      if (owns()) await this.refreshPasskeys();
    } finally {
      if (this.passkeyRegistrationRequest === current) this.passkeyRegistrationRequest = undefined;
    }
  }

  async refreshPasskeys(): Promise<void> {
    const current = this.captureContext(), request = ++this.passkeysRequestRevision;
    this.passkeys.set([]);
    const result = await this.post<{ passkeys: Array<{ id: string; createdAtUtc: string }> }>('passkeys', {});
    if (current() && request === this.passkeysRequestRevision && this.state() === 'authenticated') this.passkeys.set(result.passkeys);
  }

  async revokePasskey(factorId: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('passkeys/revoke', { factorId, code });
    if (current()) this.clear();
  }

  async enrollMfa(): Promise<void> {
    const current = this.captureContext(), challenge = this.challengeValue;
    if (!challenge || !this.enrollmentRequired() || this.stateValue() !== 'challenge' || this.mfaRequest)
      throw new Error('identity_unavailable');
    // The backend issues only one seed per challenge. Retain an already
    // authorized seed instead of clearing it and requesting another one.
    if (this.enrollmentSecret() && this.enrollmentQr()) return;
    const revision = ++this.enrollmentRevision;
    this.mfaRequest = current;
    const owns = () => current() && this.mfaRequest === current && revision === this.enrollmentRevision &&
      this.enrollmentRequired() && this.stateValue() === 'challenge';
    this.enrollmentSecret.set('');
    this.enrollmentQr.set('');
    try {
      const result = await this.post<{ secret: string; uri: string }>('mfa/enroll', { challenge }, false);
      if (!owns() || this.challengeValue !== challenge) return;
      const qr = await createTotpQr(result.secret, result.uri);
      if (!owns() || this.challengeValue !== challenge) return;
      this.enrollmentSecret.set(result.secret);
      this.enrollmentQr.set(qr);
    } finally {
      if (this.mfaRequest === current) this.mfaRequest = undefined;
    }
  }

  async refreshSessions(): Promise<void> {
    const current = this.captureContext(), request = ++this.sessionsRequestRevision;
    this.sessions.set([]);
    const result = await this.post<{ sessions: Array<{ id: string; expiresAtUtc: string; device: string; factor: string; lastSeenAtUtc: string }> }>('sessions', {});
    if (current() && request === this.sessionsRequestRevision && this.state() === 'authenticated') this.sessions.set(result.sessions);
  }

  async rotateSession(): Promise<void> {
    const current = this.captureContext();
    if (this.state() !== 'authenticated' || !this.csrfValue || this.rotationRequest)
      throw new Error('identity_unavailable');
    this.rotationRequest = current;
    try {
      const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('sessions/rotate', {});
      if (!current() || this.rotationRequest !== current || this.state() !== 'authenticated') return;
      try { this.sessionWindow.establishReceipt(result); }
      catch (error) { this.clear(); throw error; }
      const restricted = this.photoRestrictionKnown();
      this.resetActivityRequest();
      this.clearReferenceResults();
      this.clearSecurityCollections();
      this.hideRecoveryCodes();
      ++this.profilePhotoEpoch; this.profile.set(null); this.photo.set('');
      this.passkeyRegistrationRequest = undefined;
      this.csrfValue = result.csrfToken;
      ++this.pendingRequestRevision;
      this.pendingMemberships.set([]); this.pendingNextCursor.set(null);
      this.pendingLoaded.set(false); this.pendingDenied.set(false);
      this.delegationContextValue.update(v => v + 1);
      // A rotation retains the verified restriction for this same principal.
      this.photoRestrictionContext.set(restricted ? this.delegationContext() : null);
      this.idleMinutes.set(result.idleMinutes);
      this.activityLastSent = Date.now();
      await this.refreshSessions();
    } finally {
      if (this.rotationRequest === current) this.rotationRequest = undefined;
    }
  }

  async revokeSession(sessionId: string): Promise<void> {
    const current = this.captureContext();
    await this.post('sessions/revoke', { sessionId });
    if (current()) await this.refreshSessions();
  }

  async requestRecovery(mailbox: string): Promise<void> {
    await this.post('recovery/request', { mailbox }, false);
  }

  async completeRecovery(token: string, code: string, newPassword: string): Promise<void> {
    const current = this.captureContext();
    await this.post('recovery/complete', { token, code, newPassword }, false);
    if (current()) this.clear();
  }

  async changePassword(currentPassword: string, newPassword: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('password/change', { currentPassword, newPassword, code });
    if (current()) this.clear();
  }

  async replaceFactor(currentPassword: string, code: string): Promise<void> {
    const current = this.captureContext();
    if (this.state() !== 'authenticated' || !this.csrfValue || this.logoutInFlight || this.mfaRequest?.())
      throw new Error('identity_unavailable');
    this.mfaRequest = current;
    try {
      const result = await this.post<LoginReceipt>('factor/replace', { currentPassword, code });
      if (!current() || this.mfaRequest !== current) return;
      this.clear();
      if (!result || result.stepUpRequired !== true || typeof result.challenge !== 'string' ||
          !result.challenge || result.enrollmentRequired !== true || result.sessionToken)
        throw new Error('identity_unavailable');
      this.challengeValue = result.challenge;
      this.enrollmentRequired.set(true);
      this.stateValue.set('challenge');
      this.armChallengeTimeout();
    } finally {
      if (this.mfaRequest === current) this.mfaRequest = undefined;
    }
  }

  async requestMailbox(mailbox: string, code: string): Promise<void> {
    await this.post('mailbox/request', { mailbox, code });
  }

  async completeMailbox(token: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('mailbox/complete', { token, code });
    if (current()) this.clear();
  }

  async loadPendingMemberships(next = false): Promise<void> {
    const current = this.captureContext();
    const cursor = next ? this.pendingNextCursor() : 'start';
    if (!cursor) return;
    const loadRevision = ++this.pendingRequestRevision;
    let result: { requests: PendingMembershipView[]; nextCursor: string | null };
    try {
      result = await this.post<{ requests: PendingMembershipView[]; nextCursor: string | null }>(
        'memberships/pending', { cursor });
    } catch (error) {
      if (current() && loadRevision === this.pendingRequestRevision) {
        // Never retain applicant identifiers or masked PII after a failed
        // authorization revalidation, session invalidation or network error.
        this.pendingMemberships.set([]);
        this.pendingNextCursor.set(null);
        this.pendingLoaded.set(false);
        this.pendingDenied.set(error instanceof HttpErrorResponse &&
          (error.status === 401 || error.status === 403));
      }
      throw error;
    }
    if (!current() || loadRevision !== this.pendingRequestRevision ||
        this.state() !== 'authenticated') return;
    const incoming = Array.isArray(result.requests) ? result.requests : [];
    if (next) {
      const seen = new Set(this.pendingMemberships().map(item => item.id));
      this.pendingMemberships.update(previous => [
        ...previous, ...incoming.filter(item => !seen.has(item.id))
      ]);
    } else {
      this.pendingMemberships.set(incoming);
    }
    this.pendingNextCursor.set(result.nextCursor || null);
    this.pendingLoaded.set(true);
    this.pendingDenied.set(false);
  }

  async decideMembership(membershipId: string, decision: string, reason: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('memberships/decide', { membershipId, decision, reason, code });
    if (!current() || this.state() !== 'authenticated') return;
    ++this.pendingRequestRevision;
    // Never leave a stale, potentially already decided item actionable.
    this.pendingMemberships.set([]);
    this.pendingNextCursor.set(null);
    this.pendingLoaded.set(false);
    try { await this.loadPendingMemberships(); } catch { /* The approved decision stays committed; reload can be retried. */ }
  }

  // Only the four closed operations are callable by this editor. Check
  // both C05 session revision and context epoch before accepting a response.
  private async delegationPost(operation: 'catalog'|'inspect'|'prepare'|'confirm', body: object): Promise<unknown> {
    const current=this.captureContext();
    if(this.state()!=='authenticated') throw new Error('identity_unavailable');
    const response=await this.post<unknown>('delegation/'+operation,body);
    if(!current() ||
        this.state()!=='authenticated') throw new Error('identity_unavailable');
    return response;
  }
  async delegationCatalog(cursor: string): Promise<DelegationPage> {
    return decodeDelegationPage(await this.delegationPost('catalog',{cursor}));
  }
  async delegationInspect(selection: DelegationSelection): Promise<DelegationInspection> {
    return decodeInspection(await this.delegationPost('inspect',exactSelection(selection)));
  }
  async delegationPrepare(intent: DelegationIntent): Promise<DelegationChallenge> {
    return decodeDelegationChallenge(await this.delegationPost('prepare',intent));
  }
  async delegationConfirm(intent: DelegationIntent, challenge: string, code: string): Promise<void> {
    decodeDelegationAccepted(await this.delegationPost('confirm',{...intent,challenge,code}));
  }

  private async ownerRolePost(operation:'catalog'|'prepare'|'confirm',body:object):Promise<unknown>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('owner/roles/'+operation,body);
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return response;
  }
  async ownerRoleCatalog(roleCode?:string):Promise<readonly OwnerRoleChoice[]>{
    return decodeOwnerRoleCatalog(await this.ownerRolePost('catalog',roleCode===undefined?{}:{roleCode}),roleCode);
  }
  async ownerRolePrepare(choice:OwnerRoleChoice):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.ownerRolePost('prepare',exactOwnerRoleChoice(choice)));
  }
  async ownerRoleConfirm(choice:OwnerRoleChoice,challenge:string,code:string):Promise<void>{
    decodeOwnerRoleReceipt(await this.ownerRolePost('confirm',{...exactOwnerRoleChoice(choice),challenge,code}),choice);
  }

  private async ownerCeilingPost(operation:'catalog'|'prepare'|'confirm',body:object):Promise<unknown>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('owner/ceilings/'+operation,body);
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return response;
  }
  async ownerCeilingCatalog(cursor='start'):Promise<OwnerCeilingPage>{
    return decodeOwnerCeilingPage(await this.ownerCeilingPost('catalog',{cursor}));
  }
  async ownerCeilingPrepare(choice:OwnerCeilingChoice):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.ownerCeilingPost('prepare',exactOwnerCeilingChoice(choice)));
  }
  async ownerCeilingConfirm(choice:OwnerCeilingChoice,challenge:string,code:string):Promise<void>{
    decodeOwnerCeilingReceipt(await this.ownerCeilingPost('confirm',{...exactOwnerCeilingChoice(choice),challenge,code}),choice);
  }

  private async privacyPost(operation:'list'|'prepare'|'confirm',body:object):Promise<unknown>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('privacy/requests/'+operation,body);
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return response;
  }
  async privacyRequests(cursor:string):Promise<PrivacyPage>{
    return decodePrivacyPage(await this.privacyPost('list',{cursor}));
  }
  async privacyPrepare(intent:PrivacyIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyPost('prepare',intent));
  }
  async privacyConfirm(intent:PrivacyIntent,challenge:string,code:string):Promise<PrivacyReceipt>{
    return decodePrivacyReceipt(await this.privacyPost('confirm',{...intent,challenge,code}));
  }

  async privacyNotice(requestId:string):Promise<PrivacyNoticeReceipt>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('privacy/notice/read',{requestId});
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return decodePrivacyNotice(response,requestId);
  }

  async privacyProfileAccess(requestId:string):Promise<PrivacyProfileAccess>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('privacy/profile-access/read',{requestId});
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return decodePrivacyProfileAccess(response,requestId);
  }

  // The review and notice resolver share transport/session lifecycle only.
  // Their API contracts and independent backend authority remain separate.
  private async privacyDecisionPost(scope:'review'|'notice'|'profile-access'|'profile-rectification'|'profile-photo-minimization'|'profile-photo-restriction'|'identity-membership-access',operation:'catalog'|'inspect'|'prepare'|'confirm'|'read',body:object):Promise<unknown>{
    const current=this.captureContext();
    if(this.state()!=='authenticated')throw new Error('identity_unavailable');
    const response=await this.post<unknown>('privacy/'+scope+'/'+operation,body);
    if(!current()||this.state()!=='authenticated')
      throw new Error('identity_unavailable');
    return response;
  }
  async privacyReviewCatalog(cursor:string):Promise<ReviewPage>{
    return decodeReviewPage(await this.privacyDecisionPost('review','catalog',{cursor}));
  }
  async privacyReviewInspect(requestId:string):Promise<ReviewCandidate>{
    return decodeReviewCandidate(await this.privacyDecisionPost('review','inspect',{requestId}));
  }
  async privacyReviewPrepare(intent:ReviewIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('review','prepare',intent));
  }
  async privacyReviewConfirm(intent:ReviewIntent,challenge:string,code:string):Promise<ReviewReceipt>{
    return decodeReviewReceipt(await this.privacyDecisionPost('review','confirm',{...intent,challenge,code}),intent);
  }

  async privacyNoticeCatalog(cursor:string):Promise<NoticePage>{
    return decodeNoticePage(await this.privacyDecisionPost('notice','catalog',{cursor}),cursor);
  }
  async privacyNoticeInspect(requestId:string):Promise<NoticeCandidate>{
    const result=decodeNoticeCandidate(await this.privacyDecisionPost('notice','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('notice_publication_invalid');
    return result;
  }
  async privacyNoticePrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('notice','prepare',intent));
  }
  async privacyNoticeConfirm(intent:NoticePublicationIntent,outcome:NoticeOutcome,challenge:string,code:string):Promise<PrivacyNoticeReceipt>{
    return decodeNoticePublicationReceipt(await this.privacyDecisionPost('notice','confirm',{...intent,challenge,code}),intent,outcome);
  }

  async privacyRectificationCatalog(cursor:string):Promise<RectificationPage>{
    return decodeRectificationPage(await this.privacyDecisionPost('profile-rectification','catalog',{cursor}),cursor);
  }
  async privacyRectificationInspect(requestId:string):Promise<RectificationCandidate>{
    const result=decodeRectificationCandidate(await this.privacyDecisionPost('profile-rectification','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('rectification_invalid');
    return result;
  }
  async privacyRectificationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-rectification','prepare',intent));
  }
  async privacyRectificationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<RectificationReceipt>{
    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);
  }
  async privacyRectificationReceipt(requestId:string):Promise<RectificationReceipt>{
    return decodeRectificationReceipt(await this.privacyDecisionPost('profile-rectification','read',{requestId}),requestId);
  }

  async privacyPhotoMinimizationCatalog(cursor:string):Promise<PhotoMinimizationPage>{
    return decodePhotoMinimizationPage(await this.privacyDecisionPost('profile-photo-minimization','catalog',{cursor}),cursor);
  }
  async privacyPhotoMinimizationInspect(requestId:string):Promise<PhotoMinimizationCandidate>{
    const result=decodePhotoMinimizationCandidate(await this.privacyDecisionPost('profile-photo-minimization','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('photo_minimization_invalid');
    return result;
  }
  async privacyPhotoMinimizationPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-photo-minimization','prepare',intent));
  }
  async privacyPhotoMinimizationConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<PhotoMinimizationReceipt>{
    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);
  }
  async privacyPhotoMinimizationReceipt(requestId:string):Promise<PhotoMinimizationReceipt>{
    return decodePhotoMinimizationReceipt(await this.privacyDecisionPost('profile-photo-minimization','read',{requestId}),requestId);
  }

  async privacyPhotoRestrictionCatalog(cursor:string):Promise<PhotoRestrictionPage>{
    return decodePhotoRestrictionPage(await this.privacyDecisionPost('profile-photo-restriction','catalog',{cursor}),cursor);
  }
  async privacyPhotoRestrictionInspect(requestId:string):Promise<PhotoRestrictionCandidate>{
    const result=decodePhotoRestrictionCandidate(await this.privacyDecisionPost('profile-photo-restriction','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('photo_restriction_invalid');
    return result;
  }
  async privacyPhotoRestrictionPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-photo-restriction','prepare',intent));
  }
  async privacyPhotoRestrictionConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<PhotoRestrictionReceipt>{
    return decodePhotoRestrictionReceipt(await this.privacyDecisionPost('profile-photo-restriction','confirm',{...intent,challenge,code}),intent.requestId,intent.expectedRevision);
  }
  async privacyPhotoRestrictionReceipt(requestId:string):Promise<PhotoRestrictionReceipt>{
    const current=this.captureContext();
    const receipt=decodePhotoRestrictionReceipt(await this.privacyDecisionPost('profile-photo-restriction','read',{requestId}),requestId);
    if(!current()||this.state()!=='authenticated')throw new Error('identity_unavailable');
    // A verified own receipt invalidates the ordinary photo already held in this session.
    ++this.profilePhotoEpoch;this.photo.set('');
    return receipt;
  }

  async privacyIdentityMembershipCatalog(cursor:string):Promise<IdentityMembershipPage>{
    return decodeIdentityMembershipPage(await this.privacyDecisionPost('identity-membership-access','catalog',{cursor}),cursor);
  }
  async privacyIdentityMembershipInspect(requestId:string):Promise<IdentityMembershipCandidate>{
    const result=decodeIdentityMembershipCandidate(await this.privacyDecisionPost('identity-membership-access','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('identity_membership_invalid');
    return result;
  }
  async privacyIdentityMembershipPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('identity-membership-access','prepare',intent));
  }
  async privacyIdentityMembershipConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<IdentityMembershipReceipt>{
    return decodeIdentityMembershipReceipt(await this.privacyDecisionPost('identity-membership-access','confirm',{...intent,challenge,code}),intent);
  }
  async privacyIdentityMembershipRead(requestId:string):Promise<PrivacyIdentityMembershipAccess>{
    return decodePrivacyIdentityMembershipAccess(await this.privacyDecisionPost('identity-membership-access','read',{requestId}),requestId);
  }

  async privacyProfileResolverCatalog(cursor:string):Promise<ProfileResolverPage>{
    return decodeProfileResolverPage(await this.privacyDecisionPost('profile-access','catalog',{cursor}),cursor);
  }
  async privacyProfileResolverInspect(requestId:string):Promise<ProfileResolverCandidate>{
    const result=decodeProfileResolverCandidate(await this.privacyDecisionPost('profile-access','inspect',{requestId}));
    if(result.requestId.toLowerCase()!==requestId.toLowerCase())throw new Error('profile_publication_invalid');
    return result;
  }
  async privacyProfileResolverPrepare(intent:NoticePublicationIntent):Promise<DelegationChallenge>{
    return decodeDelegationChallenge(await this.privacyDecisionPost('profile-access','prepare',intent));
  }
  async privacyProfileResolverConfirm(intent:NoticePublicationIntent,challenge:string,code:string):Promise<ProfileResolverReceipt>{
    return decodeProfileResolverReceipt(await this.privacyDecisionPost('profile-access','confirm',{...intent,challenge,code}),intent);
  }

  async readPrivate(branchId: string, resourceId: string): Promise<void> {
    const current = this.captureContext(), request = ++this.privateRequestRevision;
    this.privateReference.set('');
    const result = await this.post<{ reference: string }>('private/read', { branchId, resourceId });
    if (current() && request === this.privateRequestRevision && this.state() === 'authenticated') this.privateReference.set(result.reference);
  }

  private async post<T = unknown>(operation: string, body: object, authenticated = true): Promise<T> {
    if (authenticated && !this.csrfValue) throw new Error('identity_unavailable');
    const current = this.captureContext();
    try {
      const response = await firstValueFrom(this.http.post<T>(`${API}/${operation}`, body, {
        headers: this.csrfValue ? { 'X-Crecisol-Browser': '1', 'X-Crecisol-CSRF': this.csrfValue } : { 'X-Crecisol-Browser': '1' },
        observe: 'response'
      }).pipe(timeout({ first: 12_000 })));
      if (current() && authenticated && this.state() === 'authenticated') {
        const expiry = response.headers.get('X-Crecisol-Session-Expires-At');
        const minutes = Number(response.headers.get('X-Crecisol-Idle-Minutes'));
        if (expiry) {
          this.sessionWindow.establish(expiry, minutes);
          this.idleMinutes.set(minutes);
          this.activityLastSent = Date.now();
        }
      }
      return response.body as T;
    } catch (error) {
      // A policy denial of a resource is not evidence that a session expired.
      // Session validation endpoints decide whether local identity is retained.
      if (current() && authenticated && ['sessions', 'sessions/keepalive'].includes(operation) &&
          error instanceof HttpErrorResponse && error.status === 401) {
        this.clear(); this.sessionEndedNotice.set(true);
      }
      throw error;
    }
  }

  async logout(): Promise<void> {
    if (this.logoutInFlight) throw new Error('identity_unavailable');
    this.logoutInFlight = true;
    const token = this.csrfValue;
    this.restoring.set(true);
    try {
      this.clear();
      if (token) {
        try {
          await firstValueFrom(this.http.post<void>(`${API}/logout`, {}, {
            headers: { 'X-Crecisol-Browser': '1', 'X-Crecisol-CSRF': token }, keepalive: true
          }).pipe(timeout({ first: 8000 })));
        } catch {
          // Local credentials are discarded even if server revocation is unavailable.
        }
      }
    } finally {
      this.logoutInFlight = false;
      this.restoring.set(false);
    }
  }

  /** New backup codes must remain available in Resumen until explicitly saved,
   * but never linger after logout/session expiry or the short disclosure window.
   */
  hideRecoveryCodes(): void {
    ++this.backupCodesRevision;
    if (this.backupCodesTimer !== undefined) clearTimeout(this.backupCodesTimer);
    this.backupCodesTimer = undefined;
    this.recoveryCodes.set([]);
  }
  private showRecoveryCodes(codes: readonly string[]): void {
    this.hideRecoveryCodes();
    if (codes.length === 0) return;
    const revision = this.backupCodesRevision;
    this.recoveryCodes.set(codes);
    this.backupCodesTimer = setTimeout(() => {
      if (revision === this.backupCodesRevision) this.hideRecoveryCodes();
    }, 5 * 60_000);
  }

  clear(): void {
    this.sessionEndedNotice.set(false);
    ++this.sessionRevision;
    this.mfaRequest = undefined;
    this.rotationRequest = undefined;
    this.passkeyRegistrationRequest = undefined;
    this.resetActivityRequest();
    this.delegationContextValue.update(v => v + 1);
    ++this.pendingRequestRevision;
    ++this.enrollmentRevision;
    this.discardPairing();
    if (this.challengeTimer) clearTimeout(this.challengeTimer);
    this.challengeTimer = undefined;
    this.sessionWindow.clear();
    this.activityLastSent = 0;
    this.idleMinutes.set(30);
    this.challengeValue = null;
    this.csrfValue = null;
    this.stateValue.set('anonymous');
    this.enrollmentRequired.set(false);
    this.enrollmentSecret.set('');
    this.enrollmentQr.set('');
    this.clearSecurityCollections();
    this.clearReferenceResults();
    this.hideRecoveryCodes();
    this.pendingMemberships.set([]);
    this.pendingNextCursor.set(null);
    this.pendingLoaded.set(false);
    this.pendingDenied.set(false);
    this.profile.set(null); this.photo.set(''); this.photoRestrictionContext.set(null);
  }

  static publicError(error: unknown): string {
    if (error instanceof HttpErrorResponse && error.status === 0)
      return 'El servicio de identidad no está disponible. Inténtalo de nuevo.';
    return 'No se pudo completar la solicitud. Revisa los datos e inténtalo de nuevo.';
  }
}

