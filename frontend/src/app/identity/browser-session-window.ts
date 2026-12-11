/** The server determines the sliding expiry on each validated request.
 * The browser only clears private UI when that server-issued deadline passes.
 * No browser event can extend authority without a successful API keepalive. */
export class BrowserSessionWindow {
  private expiryTimer: ReturnType<typeof setTimeout> | undefined;
  private deadline: { wall: number; monotonic: number } | undefined;
  private readonly recheck = (): void => {
    const deadline = this.deadline;
    if (deadline) this.schedule(deadline);
  };

  constructor(private readonly expired: () => void) {}
  establishReceipt(receipt: { readonly csrfToken: string; readonly expiresAtUtc: string; readonly idleMinutes: number }): void {
    if (!receipt || typeof receipt.csrfToken !== 'string' || !/^[0-9a-f]{64}$/i.test(receipt.csrfToken) ||
        typeof receipt.expiresAtUtc !== 'string') throw new Error('identity_unavailable');
    this.establish(receipt.expiresAtUtc, receipt.idleMinutes);
  }
  establish(expiresAtUtc: string, idleMinutes: number): void {
    const wall = Date.parse(expiresAtUtc);
    const remaining = wall - Date.now();
    if (!Number.isInteger(idleMinutes) || idleMinutes < 5 || idleMinutes > 120 ||
        !Number.isFinite(remaining) || remaining <= 0 ||
        remaining > idleMinutes * 60_000 + 90_000)
      throw new Error('identity_unavailable');
    this.clear();
    const deadline = { wall, monotonic: performance.now() + remaining };
    this.deadline = deadline;
    // Suspended/background tabs may not receive their timer on time. Recheck
    // on resume, without requesting a session extension or changing authority.
    if (typeof document !== 'undefined') document.addEventListener('visibilitychange', this.recheck);
    if (typeof window !== 'undefined') {
      window.addEventListener('focus', this.recheck);
      window.addEventListener('pageshow', this.recheck);
    }
    // Never invoke the expiry callback synchronously while a caller is
    // accepting a new receipt. The callback runs after the current JS turn.
    this.expiryTimer = setTimeout(() => this.schedule(deadline), remaining);
  }
  clear(): void {
    if (this.expiryTimer !== undefined) clearTimeout(this.expiryTimer);
    this.expiryTimer = undefined;
    this.deadline = undefined;
    if (typeof document !== 'undefined') document.removeEventListener('visibilitychange', this.recheck);
    if (typeof window !== 'undefined') {
      window.removeEventListener('focus', this.recheck);
      window.removeEventListener('pageshow', this.recheck);
    }
  }
  private schedule(deadline: { wall: number; monotonic: number }): void {
    if (this.deadline !== deadline) return;
    if (this.expiryTimer !== undefined) clearTimeout(this.expiryTimer);
    // Neither a backwards wall-clock adjustment nor delayed timers can
    // increase the locally accepted lifetime. Only establish may renew it.
    const remaining = Math.min(deadline.wall - Date.now(), deadline.monotonic - performance.now());
    if (remaining <= 0) {
      this.clear();
      this.expired();
      return;
    }
    this.expiryTimer = setTimeout(() => this.schedule(deadline), remaining);
  }
}
