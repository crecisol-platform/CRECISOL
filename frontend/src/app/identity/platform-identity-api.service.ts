import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';
import { canonicalPhotoPixels } from './canonical-photo-pixels';
import { BrowserSessionWindow } from './browser-session-window';
import { createTotpQr } from './totp-setup-qr';

/** Closed platform identity realm. It cannot reuse a tenant CSRF proof,
 * session cookie, account, membership or recovery permission. */
@Injectable({ providedIn: 'root' })
export class PlatformIdentityApiService {
  private readonly http = inject(HttpClient);
  private csrf = '';
  private challenge = '';
  private challengeTimer: ReturnType<typeof setTimeout> | undefined;
  private sessionRevision = 0;
  // Old authorized responses may not restore state after a newer denial.
  private caseRequestRevision = 0;
  private sessionsRequestRevision = 0;
  private abuseRequestRevision = 0;
  private profileRequestRevision = 0;
  private sessionPolicyRequestRevision = 0;
  readonly idleMinutes = signal(30);
  readonly sessionPolicy = signal<{ idleMinutes: number; revision: number; canManage: boolean } | null>(null);
  private activityLastSent = 0;
  private activityInFlight = false;
  private activityRequestRevision = 0;
  private mfaRequest: (() => boolean) | undefined;
  private rotationRequest: (() => boolean) | undefined;
  private logoutInFlight = false;
  private credentialConfirmationOwner: (() => boolean) | undefined;
  readonly state = signal<'anonymous' | 'challenge' | 'authenticated'>('anonymous');
  readonly restoring = signal(true);
  // In-memory, unprivileged notice for revoked/expired operator sessions only.
  readonly sessionEndedNotice = signal(false);
  readonly handoffShare = signal('');
  readonly profile = signal<{ displayName: string; language: string; timeZone: string } | null>(null);
  readonly photo = signal('');
  readonly abuse = signal<ReadonlyArray<{ kind: string; count: number }>>([]);
  readonly recoveryReference = signal('');
  readonly locatedCase = signal('');
  readonly operatorRecoverySeed = signal('');
  readonly operatorRecoveryQr = signal('');
  readonly factorSecret = signal('');
  readonly factorQr = signal('');
  readonly recoveryCodes = signal<readonly string[]>([]);
  readonly sessions = signal<ReadonlyArray<{ id: string; device: string; lastSeenAtUtc: string; expiresAtUtc: string }>>([]);
  readonly sessionsLoaded = signal(false);
  readonly profileLoaded = signal(false);
  readonly abuseLoaded = signal(false);
  readonly caseLoaded = signal(false);
  private recoveryChallenge = '';
  private recoveryCase = '';
  private factorChallenge = '';
  // Revision gates prevent a cancelled/expired async QR from restoring a secret.
  private factorQrRevision = 0;
  private recoveryQrRevision = 0;
  private recoveryRequestRevision = 0;
  private backupTimeout: ReturnType<typeof setTimeout> | undefined;
  private backupCodesRevision = 0;
  private factorTimeout: ReturnType<typeof setTimeout> | undefined;
  private recoveryTimeout: ReturnType<typeof setTimeout> | undefined;
  private shareTimeout: ReturnType<typeof setTimeout> | undefined;
  // A suspended tab must not log out another active tab sharing this HttpOnly cookie.
  // Server expiry/revocation is enforced independently on every API call.
  private readonly sessionWindow = new BrowserSessionWindow(() => {
    this.clear(); this.sessionEndedNotice.set(true);
  });
  readonly case = signal<{ caseId: string; readyAtUtc: string | null; blocked: boolean; consumed: boolean } | null>(null);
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
      const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('restore', {});
      if (revision !== this.sessionRevision) return;
      this.sessionWindow.establishReceipt(result);
      this.csrf = result.csrfToken;
      this.idleMinutes.set(result.idleMinutes); this.activityLastSent = Date.now(); this.state.set('authenticated');
    } catch { if (revision === this.sessionRevision) this.clear(); }
    finally { if (!this.logoutInFlight) this.restoring.set(false); }
  }
  private armChallengeTimeout(): void {
    if (this.challengeTimer !== undefined) clearTimeout(this.challengeTimer);
    const current = this.captureContext();
    this.challengeTimer = setTimeout(() => {
      if (current() && this.state() === 'challenge') this.clear();
    }, 2 * 60_000);
  }
  async login(mailbox: string, password: string): Promise<void> {
    if (this.logoutInFlight) throw new Error('identity_unavailable');
    this.clear();
    const revision = this.sessionRevision;
    const result = await this.post<{ challenge: string }>('login', { mailbox, password });
    if (revision !== this.sessionRevision) return;
    if (!result || typeof result.challenge !== 'string' || !result.challenge) throw new Error('identity_unavailable');
    this.challenge = result.challenge; this.state.set('challenge');
    this.armChallengeTimeout();
  }
  async mfa(code: string): Promise<void> {
    const current = this.captureContext(), challenge = this.challenge;
    if (!challenge || this.state() !== 'challenge' || this.mfaRequest) throw new Error('identity_unavailable');
    this.mfaRequest = current;
    try {
      const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('mfa', { challenge, code });
      if (!current() || this.mfaRequest !== current) return;
      try { this.sessionWindow.establishReceipt(result); }
      catch (error) { this.clear(); throw error; }
      if (this.challengeTimer !== undefined) clearTimeout(this.challengeTimer);
      this.challengeTimer = undefined;
      this.challenge = ''; this.csrf = result.csrfToken; this.idleMinutes.set(result.idleMinutes); this.activityLastSent = Date.now(); this.state.set('authenticated');
    } finally {
      if (this.mfaRequest === current) this.mfaRequest = undefined;
    }
  }
  private clearCaseResults(): void {
    ++this.caseRequestRevision;
    if (this.shareTimeout !== undefined) clearTimeout(this.shareTimeout);
    this.shareTimeout = undefined;
    this.case.set(null); this.caseLoaded.set(false);
    this.locatedCase.set(''); this.handoffShare.set('');
  }
  private beginCaseRequest(): () => boolean {
    if (this.state() !== 'authenticated' || !this.csrf) throw new Error('identity_unavailable');
    this.clearCaseResults();
    const current = this.captureContext(), request = this.caseRequestRevision;
    return () => current() && request === this.caseRequestRevision;
  }
  async lookup(caseId: string): Promise<void> {
    const current = this.beginCaseRequest();
    const result = await this.post<{ caseId: string; readyAtUtc: string | null; blocked: boolean; consumed: boolean }>('case', { caseId });
    if (current()) { this.case.set(result); this.caseLoaded.set(true); }
  }
  async findCase(mailbox: string, realm: string, reason: string, code: string): Promise<void> {
    const current = this.beginCaseRequest();
    const result = await this.post<{ caseId: string }>('cases/find', { mailbox, realm, reason, code });
    if (current()) this.locatedCase.set(result.caseId);
  }
  async review(caseId: string, decision: string, evidenceHash: string, reason: string, code: string): Promise<void> {
    const current = this.beginCaseRequest();
    await this.post('review', { caseId, decision, identityVerified: 'true', evidenceHash, reason, code });
    if (current()) await this.lookup(caseId);
  }
  async releaseShare(caseId: string, code: string): Promise<void> {
    const current = this.beginCaseRequest();
    const result = await this.post<{ share: string }>('release-share', { caseId, code });
    if (!current()) return;
    this.handoffShare.set(result.share);
    this.shareTimeout = setTimeout(() => {
      if (current()) { this.shareTimeout = undefined; this.handoffShare.set(''); }
    }, 30 * 60_000);
  }
  async logout(): Promise<void> {
    if (this.logoutInFlight) throw new Error('identity_unavailable');
    // Tear down private state before waiting on an untrusted network response.
    this.logoutInFlight = true;
    const csrf = this.csrf;
    this.restoring.set(true);
    try {
      this.clear();
      try {
        await firstValueFrom(this.http.post<void>('/api/v1/platform-identity/logout', {}, {
          headers: csrf ? { 'X-Crecisol-Browser': '1', 'X-Crecisol-CSRF': csrf } : { 'X-Crecisol-Browser': '1' },
          keepalive: true
        }).pipe(timeout({ first: 8000 })));
      } catch { /* Local privacy teardown is already complete. */ }
    } finally {
      this.logoutInFlight = false;
      this.restoring.set(false);
    }
  }
  async loadProfile(): Promise<void> {
    const current = this.captureContext(), request = ++this.profileRequestRevision;
    this.profile.set(null); this.photo.set(''); this.profileLoaded.set(false);
    try {
      const profile = await this.post<{ displayName: string; language: string; timeZone: string; hasPhoto: boolean }>('profile/read', {});
      if (!current() || request !== this.profileRequestRevision ||
          this.state() !== 'authenticated') return;
      if (profile.hasPhoto) {
        const photo = await this.post<{ png: string }>('profile/photo', {});
        if (!current() || request !== this.profileRequestRevision ||
            this.state() !== 'authenticated') return;
        if (!/^[A-Za-z0-9+/=]+$/.test(photo.png) || photo.png.length > 32768) throw new Error('identity_unavailable');
        this.photo.set('data:image/png;base64,' + photo.png);
      }
      this.profile.set(profile); this.profileLoaded.set(true);
    } catch (error) {
      if (current() && request === this.profileRequestRevision) {
        this.profile.set(null); this.photo.set(''); this.profileLoaded.set(false);
      }
      throw error;
    }
  }
  // Bind a multi-step action to the context that started it, not to whatever
  // credentials happen to be current when a local decode or HTTP receipt ends.
  private captureContext(): () => boolean {
    const revision = this.sessionRevision, csrf = this.csrf, state = this.state(), challenge = this.challenge;
    return () => revision === this.sessionRevision && csrf === this.csrf &&
      state === this.state() && challenge === this.challenge;
  }
  async saveProfile(displayName: string, language: string, timeZone: string): Promise<void> {
    const current = this.captureContext();
    await this.post('profile/save', { displayName, language, timeZone });
    if (current()) await this.loadProfile();
  }
  async uploadPhoto(file: File): Promise<void> {
    const current = this.captureContext();
    if (this.state() !== 'authenticated' || !this.csrf) throw new Error('identity_unavailable');
    const pixels = await canonicalPhotoPixels(file);
    if (!current()) throw new Error('identity_unavailable');
    await this.post('profile/photo-upload', { pixels });
    if (current()) await this.loadProfile();
  }
  async loadAbuse(): Promise<void> {
    const current = this.captureContext(), request = ++this.abuseRequestRevision;
    this.abuse.set([]); this.abuseLoaded.set(false);
    try {
      const result = await this.post<{ signals: Array<{ kind: string; count: number }> }>('abuse-summary', {});
      if (current() && request === this.abuseRequestRevision &&
          this.state() === 'authenticated') {
        this.abuse.set(Array.isArray(result.signals) ? result.signals : []);
        this.abuseLoaded.set(true);
      }
    } catch (error) {
      if (current() && request === this.abuseRequestRevision) {
        this.abuse.set([]); this.abuseLoaded.set(false);
      }
      throw error;
    }
  }
  async loadSessionPolicy(): Promise<void> {
    const current = this.captureContext(), request = ++this.sessionPolicyRequestRevision;
    // Never present previous administrator permissions while a fresh policy is unverified.
    this.sessionPolicy.set(null);
    try {
      const policy = await this.post<{ idleMinutes: number; revision: number; canManage: boolean }>('session-policy', {});
      if (current() && request === this.sessionPolicyRequestRevision &&
          this.state() === 'authenticated') this.sessionPolicy.set(policy);
    } catch (error) {
      if (current() && request === this.sessionPolicyRequestRevision)
        this.sessionPolicy.set(null);
      throw error;
    }
  }
  async updateSessionPolicy(minutes: string, expectedRevision: string, code: string): Promise<void> {
    const current = this.captureContext(), request = ++this.sessionPolicyRequestRevision;
    try {
      const policy = await this.post<{ idleMinutes: number; revision: number; canManage: boolean }>(
        'session-policy/update', { minutes, expectedRevision, code });
      if (current() && request === this.sessionPolicyRequestRevision &&
          this.state() === 'authenticated') this.sessionPolicy.set(policy);
    } catch (error) {
      // A revoked role or stale expected revision cannot leave the old edit affordance visible.
      if (current() && request === this.sessionPolicyRequestRevision)
        this.sessionPolicy.set(null);
      throw error;
    }
  }
  async loadSessions(): Promise<void> {
    const current = this.captureContext(), request = ++this.sessionsRequestRevision;
    this.sessions.set([]); this.sessionsLoaded.set(false);
    try {
      const result = await this.post<{ sessions: Array<{ id: string; device: string; lastSeenAtUtc: string; expiresAtUtc: string }> }>('sessions', {});
      if (current() && request === this.sessionsRequestRevision &&
          this.state() === 'authenticated') {
        this.sessions.set(Array.isArray(result.sessions) ? result.sessions : []);
        this.sessionsLoaded.set(true);
      }
    } catch (error) {
      if (current() && request === this.sessionsRequestRevision) {
        this.sessions.set([]); this.sessionsLoaded.set(false);
      }
      throw error;
    }
  }
  async rotateSession(): Promise<void> {
    const current = this.captureContext();
    if (this.state() !== 'authenticated' || !this.csrf || this.rotationRequest)
      throw new Error('identity_unavailable');
    this.rotationRequest = current;
    try {
      const result = await this.post<{ csrfToken: string; expiresAtUtc: string; idleMinutes: number }>('sessions/rotate', {});
      if (!current() || this.rotationRequest !== current || this.state() !== 'authenticated') return;
      try { this.sessionWindow.establishReceipt(result); }
      catch (error) { this.clear(); throw error; }
      this.resetActivityRequest();
      this.clearCaseResults();
      this.discardFactorSetup(); this.discardRecoverySetup();
      this.credentialConfirmationOwner = undefined;
      this.hideBackups();
      ++this.profileRequestRevision; this.profile.set(null); this.photo.set(''); this.profileLoaded.set(false);
      ++this.sessionPolicyRequestRevision; this.sessionPolicy.set(null);
      ++this.abuseRequestRevision; this.abuse.set([]); this.abuseLoaded.set(false);
      this.csrf = result.csrfToken; this.idleMinutes.set(result.idleMinutes); this.activityLastSent = Date.now(); await this.loadSessions();
    } finally {
      if (this.rotationRequest === current) this.rotationRequest = undefined;
    }
  }
  async revokeSession(sessionId: string): Promise<void> {
    const current = this.captureContext();
    await this.post('sessions/revoke', { sessionId });
    if (current()) await this.loadSessions();
  }
  async revokeAll(code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('sessions/revoke-all', { code });
    if (current()) this.clear();
  }
  async changePassword(currentPassword: string, newPassword: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('password/change', { currentPassword, newPassword, code });
    if (current()) this.clear();
  }
  async requestMailbox(mailbox: string, code: string): Promise<void> { await this.post('mailbox/request', { mailbox, code }); }
  async completeMailbox(token: string, code: string): Promise<void> {
    const current = this.captureContext();
    await this.post('mailbox/complete', { token, code });
    if (current()) this.clear();
  }
  async replaceFactor(currentPassword: string, code: string): Promise<void> {
    if (this.state() !== 'authenticated' || !this.csrf) throw new Error('identity_unavailable');
    this.discardFactorSetup();
    const current = this.captureContext(), revision = this.factorQrRevision;
    const owns = () => current() && revision === this.factorQrRevision;
    const result = await this.post<{ challenge: string; secret: string; uri: string }>('factor/replace', { currentPassword, code });
    if (revision !== this.factorQrRevision || !current()) return;
    const qr = await createTotpQr(result.secret, result.uri);
    if (revision !== this.factorQrRevision || !current()) return;
    this.factorChallenge = result.challenge; this.factorSecret.set(result.secret); this.factorQr.set(qr);
    this.factorTimeout = setTimeout(() => { if (owns()) this.discardFactorSetup(); }, 5 * 60_000);
  }
  async confirmFactor(code: string): Promise<void> {
    const current = this.captureContext(), revision = this.factorQrRevision, challenge = this.factorChallenge;
    if (!challenge || this.state() !== 'authenticated' || !this.csrf || this.logoutInFlight || this.credentialConfirmationOwner)
      throw new Error('identity_unavailable');
    this.credentialConfirmationOwner = current;
    try {
      const result = await this.post<{ recoveryCodes: string[] }>('factor/confirm', { challenge, code });
      if (!current() || this.credentialConfirmationOwner !== current || revision !== this.factorQrRevision || challenge !== this.factorChallenge) return;
      this.clear(); this.showBackups(result.recoveryCodes);
    } finally {
      if (this.credentialConfirmationOwner === current) this.credentialConfirmationOwner = undefined;
    }
  }
  async requestRecovery(mailbox: string): Promise<boolean> {
    // Starting another assisted recovery discards any previous local preparation.
    this.discardRecoverySetup();
    const current = this.captureContext(), request = this.recoveryRequestRevision;
    const owns = () => current() && request === this.recoveryRequestRevision;
    let result: { reference: string };
    try {
      result = await this.post<{ reference: string }>('operator-recovery/request', { mailbox, automaticMethodsUnavailable: 'true' });
    } catch (error) {
      if (!owns()) return false;
      throw error;
    }
    if (!owns()) return false;
    this.recoveryReference.set(result.reference);
    return true;
  }
  async completeRecovery(caseId: string, shareA: string, shareB: string, newPassword: string): Promise<void> {
    this.discardRecoverySetup();
    const current = this.captureContext(), revision = this.recoveryQrRevision;
    const owns = () => current() && revision === this.recoveryQrRevision;
    const result = await this.post<{ challenge: string; secret: string; uri: string }>('operator-recovery/complete', { caseId, shareA, shareB, newPassword });
    if (revision !== this.recoveryQrRevision || !current()) return;
    const qr = await createTotpQr(result.secret, result.uri);
    if (revision !== this.recoveryQrRevision || !current()) return;
    this.recoveryCase = caseId; this.recoveryChallenge = result.challenge;
    this.operatorRecoverySeed.set(result.secret); this.operatorRecoveryQr.set(qr);
    this.recoveryTimeout = setTimeout(() => { if (owns()) this.discardRecoverySetup(); }, 5 * 60_000);
  }
  async confirmRecovery(code: string): Promise<void> {
    const current = this.captureContext(), revision = this.recoveryQrRevision, caseId = this.recoveryCase, token = this.recoveryChallenge;
    if (!caseId || !token || this.logoutInFlight || this.credentialConfirmationOwner) throw new Error('identity_unavailable');
    this.credentialConfirmationOwner = current;
    try {
      const result = await this.post<{ recoveryCodes: string[] }>('operator-recovery/enroll', { caseId, token, code });
      if (!current() || this.credentialConfirmationOwner !== current || revision !== this.recoveryQrRevision || caseId !== this.recoveryCase || token !== this.recoveryChallenge) return;
      this.clear(); this.showBackups(result.recoveryCodes);
    } finally {
      if (this.credentialConfirmationOwner === current) this.credentialConfirmationOwner = undefined;
    }
  }
  async reportIncident(token: string): Promise<void> {
    const revision = this.sessionRevision, csrf = this.csrf;
    const state = this.state(), challenge = this.challenge;
    await this.post('incidents/report', { token });
    // A neutral report receipt is not authority over a later operator session.
    if (revision === this.sessionRevision && csrf === this.csrf &&
        state === this.state() && challenge === this.challenge) this.clear();
  }
  private async post<T = unknown>(route: string, body: object): Promise<T> {
    const current = this.captureContext();
    try {
      const response = await firstValueFrom(this.http.post<T>(`/api/v1/platform-identity/${route}`, body, {
        headers: this.csrf ? { 'X-Crecisol-Browser': '1', 'X-Crecisol-CSRF': this.csrf } : { 'X-Crecisol-Browser': '1' },
        keepalive: route === 'logout',
        observe: 'response'
      }).pipe(timeout({ first: 12_000 })));
      if (route !== 'incidents/report' && current() && this.state() === 'authenticated') {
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
      if (current() && error instanceof HttpErrorResponse &&
          error.status === 401 && ['session', 'sessions', 'sessions/keepalive'].includes(route)) {
        this.clear(); this.sessionEndedNotice.set(true);
      }
      throw error;
    }
  }
  discardFactorSetup(): void {
    ++this.factorQrRevision;
    if (this.factorTimeout) clearTimeout(this.factorTimeout);
    this.factorTimeout = undefined; this.factorChallenge = '';
    this.factorSecret.set(''); this.factorQr.set('');
  }
  discardRecoverySetup(): void {
    ++this.recoveryQrRevision;
    ++this.recoveryRequestRevision;
    if (this.recoveryTimeout) clearTimeout(this.recoveryTimeout);
    this.recoveryTimeout = undefined; this.recoveryCase = ''; this.recoveryChallenge = '';
    this.operatorRecoverySeed.set(''); this.operatorRecoveryQr.set('');
    this.recoveryReference.set('');
  }
  clear(): void {
    if (this.challengeTimer !== undefined) clearTimeout(this.challengeTimer);
    this.challengeTimer = undefined;
    this.sessionEndedNotice.set(false);
    ++this.sessionRevision;
    this.mfaRequest = undefined;
    this.rotationRequest = undefined;
    this.credentialConfirmationOwner = undefined;
    this.resetActivityRequest();
    this.clearCaseResults();
    ++this.sessionsRequestRevision;
    ++this.abuseRequestRevision;
    ++this.profileRequestRevision;
    ++this.sessionPolicyRequestRevision;
    this.caseLoaded.set(false); this.sessionsLoaded.set(false);
    this.abuseLoaded.set(false); this.profileLoaded.set(false);
    ++this.factorQrRevision;
    ++this.recoveryQrRevision;
    ++this.recoveryRequestRevision;
    this.hideBackups();
    for (const timer of [this.factorTimeout, this.recoveryTimeout]) if (timer) clearTimeout(timer);
    this.factorTimeout = undefined; this.recoveryTimeout = undefined;
    this.csrf = ''; this.challenge = ''; this.state.set('anonymous'); this.profile.set(null); this.photo.set(''); this.abuse.set([]);
    this.recoveryCase = ''; this.recoveryChallenge = ''; this.factorChallenge = ''; this.factorSecret.set(''); this.factorQr.set(''); this.operatorRecoverySeed.set(''); this.operatorRecoveryQr.set('');
    // A recovery case reference is never kept after logout/session teardown.
    this.recoveryReference.set('');
    this.sessions.set([]);
    this.sessionPolicy.set(null);
    this.idleMinutes.set(30);
    this.activityLastSent = 0;
    this.sessionWindow.clear();
  }
  private hideBackups(): void {
    ++this.backupCodesRevision;
    if (this.backupTimeout !== undefined) clearTimeout(this.backupTimeout);
    this.backupTimeout = undefined;
    this.recoveryCodes.set([]);
  }
  private showBackups(codes: readonly string[]): void {
    this.hideBackups();
    if (codes.length === 0) return;
    const revision = this.backupCodesRevision;
    this.recoveryCodes.set(codes);
    this.backupTimeout = setTimeout(() => {
      if (revision === this.backupCodesRevision) this.hideBackups();
    }, 5 * 60_000);
  }
}
