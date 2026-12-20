// auth.service.ts
import { Injectable, Inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, BehaviorSubject, of, delay, tap } from 'rxjs';
import { API_BASE_URL } from './../app.config';
import { Router } from '@angular/router';

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private userIdSubject = new BehaviorSubject<string | null>(null);
  userId$ = this.userIdSubject.asObservable();
  apiUrl: any;

  constructor(
    private http: HttpClient,
    private router: Router,
    @Inject(API_BASE_URL) private baseUrl: string
  ) { }

  isAuthenticated(): boolean {
    // Проверяем localStorage/token/session
    return localStorage.getItem('userId') != null;
  }

  // Get user ID from server
  getUserId(): Observable<any> {
    return this.http.get<any>(this.baseUrl + '/auth/status', { withCredentials: true });
  }

  // Load and cache user ID
  loadUserId(): void {
    const cachedUserId = localStorage.getItem('userId');
    if (cachedUserId) {
      this.userIdSubject.next(cachedUserId); // ← Мгновенно показываем старый ID
    }

    this.getUserId().subscribe({
      next: (result) => {
        const userId = result?.userId || result?.id || result?.username || null;
        this.userIdSubject.next(userId);
        if (userId) {
          localStorage.setItem('userId', userId); // Optional: cache in localStorage
        } else {
          localStorage.removeItem('userId');
        }
      },
      error: (error) => {
        console.error('Failed to load user ID:', error);
        this.userIdSubject.next(null);
      }
    });
  }

  // Get cached user ID
  getCachedUserId(): string | null {
    return this.userIdSubject.value || localStorage.getItem('userId');
  }

  login(email: string, password: string, redirectTo: string = '/profile'): Observable<any> {
    //return of({ success: true }).pipe(delay(1000));
    return this.http.post<any>(this.baseUrl + '/auth/login', { username: email, password }, { withCredentials: true })
      .pipe(tap(response => {
        const userId = response.userId || response.id;
        if (userId) {
          localStorage.setItem('userId', userId);
          this.userIdSubject.next(userId);
        }
        //this.router.navigate(['/profile']);
        window.location.href = redirectTo;
      }
      ));
  }

  logout(): void {
    console.log('=== LOGOUT START ===');
    console.log('Cookies before logout:', document.cookie);
    console.log('localStorage userId:', localStorage.getItem('userId'));
    localStorage.removeItem('userId');
    this.http.get<any>(this.baseUrl + '/auth/logout', { withCredentials: true })
      .subscribe(() => {
        localStorage.removeItem('userId');        
        this.userIdSubject.next(null);
        document.cookie = "auth=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/";
        document.cookie = "UserId=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/";
        window.location.href = '/auth';
      });    
  }

  handleAuth(code: any, userId: any) {    
    //localStorage.setItem('code', code);
    localStorage.setItem('userId', userId);
    this.userIdSubject.next(userId);
    window.location.href = '/profile';
    //this.router.navigate(['/profile']);
  }

  register(email: string, password: string, website = '', formStartedAtUnixMs?: number): Observable<{ Success: boolean; message: string; userId?: string }> {
    return this.http.post<{ Success: boolean; message: string; userId?: string }>(this.baseUrl + '/auth/register', {
      username: email,
      password,
      website,
      formStartedAtUnixMs
    });
  }

  confirmEmail(token: string, email: string) {
    return this.http.get(
      `${this.baseUrl}/Email/confirm?token=${encodeURIComponent(token)}&email=${encodeURIComponent(email)}`
    );
  }

  socialLogin(provider: 'vk' | 'mailru', data: any): Observable<any> {
    console.log('socialLogin - ', provider);
    return new Observable(observer => {
      this.http.get<{ url: string }>(this.baseUrl + '/oauth/' + provider + '/callback').subscribe({
        next: (response) => {
          console.log('socialLogin ', provider);
          const popup = window.open(
            response.url,
            'VKAuth',
            'width=600,height=700,scrollbars=yes,resizable=yes'
          );

          if (!popup) {
            observer.error('Блокировщик всплывающих окон. Разрешите всплывающие окна.');
            return;
          }

          const messageHandler = (event: MessageEvent) => {
            if (event.origin !== window.location.origin) return;

            if (event.data.type === 'VK_AUTH_SUCCESS') {
              window.removeEventListener('message', messageHandler);             
              localStorage.setItem('auth_token', event.data.token);
              observer.next(event.data);
              observer.complete();
            } else if (event.data.type === 'VK_AUTH_ERROR') {
              window.removeEventListener('message', messageHandler);
              observer.error(event.data.error);
            }
          };

          window.addEventListener('message', messageHandler);

          const checkClosed = setInterval(() => {
            if (popup.closed) {
              clearInterval(checkClosed);
              window.removeEventListener('message', messageHandler);
              observer.error('Окно авторизации закрыто');
            }
          }, 1000);
        },
        error: (err) => observer.error(err)
      });
    });
  }

  verifyVkToken(vkData: any): Observable<any> {
    // Отправляем объект, который пришел от VK SDK (id_token, access_token и т.д.)
    return this.http.post(`${this.baseUrl}/oauth/vk/verify-token-fast`, vkData);
  }

  completeVkLogin(vkData: any, onFinished?: () => void): void {
    this.verifyVkToken(vkData).subscribe({
      next: (res) => this.finishVkLogin(res, onFinished),
      error: (err) => {
        onFinished?.();
        console.error('Ошибка верификации VK:', err);
      }
    });
  }

  /**
   * Обмен кода VK ID делается на бэкенде: id.vk.ru не разрешает CORS
   * для сторонних сайтов, поэтому VKID.Auth.exchangeCode в браузере падает.
   */
  exchangeVkCode(
    code: string,
    deviceId: string | null | undefined,
    onFinished?: () => void,
    stateFromUrl?: string | null
  ): void {
    const codeVerifier = this.readVkCookie('codeVerifier') ?? '';
    const state = this.readVkCookie('state') ?? stateFromUrl ?? '';
    const payload = {
      code,
      device_id: deviceId ?? '',
      code_verifier: codeVerifier,
      state,
      redirect_uri: window.location.origin
    };

    console.info('[VKID-DIAG] exchange request', {
      url: `${this.baseUrl}/oauth/vk/exchange-code`,
      codeLen: code?.length ?? 0,
      deviceId: !!deviceId,
      verifierLen: codeVerifier.length,
      stateLen: state.length,
      stateFromUrl: !!stateFromUrl,
      redirectUri: payload.redirect_uri
    });

    this.http.post(`${this.baseUrl}/oauth/vk/exchange-code`, payload).subscribe({
      next: (res) => this.finishVkLogin(res, onFinished),
      error: (err) => {
        onFinished?.();
        console.error('[VKID-DIAG] exchange failed', {
          status: err?.status,
          statusText: err?.statusText,
          body: typeof err?.error === 'string' ? err.error.slice(0, 1000) : err?.error
        });
      }
    });
  }

  private finishVkLogin(res: any, onFinished?: () => void): void {
    console.info('[VKID-DIAG] login success', {
      userId: res?.user_id,
      tokenLen: res?.token?.length ?? 0
    });
    onFinished?.();
    localStorage.setItem('auth_token', res.token);
    localStorage.setItem('userId', res.user_id);
    window.location.href = '/profile';
  }

  private readVkCookie(name: string): string | null {
    const match = document.cookie.match(new RegExp(`(?:^|; )vkid_sdk:${name}=([^;]*)`));
    return match ? decodeURIComponent(match[1]) : null;
  }

  forgotPassword(email: string): Observable<{ success: boolean; message: string }> {
    return this.http.post<{ success: boolean; message: string }>(
      this.baseUrl + '/auth/forgot-password',
      { email }
    );
  }

  resetPassword(email: string, token: string, newPassword: string): Observable<{ success: boolean; message: string }> {
    return this.http.post<{ success: boolean; message: string }>(
      this.baseUrl + '/auth/reset-password',
      { email, token, newPassword }
    );
  }
}
