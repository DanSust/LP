import { AfterViewInit, Component, Inject, OnDestroy, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule } from '@angular/forms';
import { AbstractControl, FormBuilder, FormGroup, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { AuthService } from './../services/AuthService';
import { TelegrmaComponent } from './Telegram/telegram.component';
import { ActivatedRoute, Router } from '@angular/router';
import { API_BASE_URL } from '../app.config';
import { ToastService } from '../common/toast.service';

const passwordMatchValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const password = control.get('password')?.value;
  const confirmPassword = control.get('confirmPassword')?.value;
  return !confirmPassword || password === confirmPassword ? null : { passwordMismatch: true };
};

declare global {
  interface Window {
    VKIDSDK?: any;
  }
}

@Component({
  selector: 'app-auth',
  standalone: true,
  imports: [
    CommonModule,
    TelegrmaComponent,
    ReactiveFormsModule // <-- Add this line
  ],
  //template: `<div *ngIf="visible">Hi</div>`,
  templateUrl: './auth.component.html',
  styleUrls: ['./auth.component.scss']
})
export class AuthComponent implements AfterViewInit, OnInit, OnDestroy {
  public loginForm: FormGroup;
  public registerForm: FormGroup;
  public forgotPasswordForm: FormGroup;
  public activeTab: 'login' | 'register' | 'forgot' = 'login';
  public isLoading = false;
  public registerErrorMessage: string | null = null;
  public registerFormStartedAt = Date.now();
  get acceptTerms() { return this.registerForm.get('acceptTerms'); }


  private readonly authTelUrl = `${window.location.origin}/api/auth/telegram/verify`;
  private vkInitialized = false;
  private vkScriptId = 'vk-sdk-script';
  private vkScriptPromise: Promise<void> | null = null;

  constructor(
    @Inject(API_BASE_URL) private baseUrl: string,
    private fb: FormBuilder,
    private authService: AuthService,
    private toast: ToastService,
    private router: Router,
    private route: ActivatedRoute
  ) {
    // Создаем формы в конструкторе - это гарантирует их инициализацию
    this.loginForm = this.fb.group({
      email: ['', [Validators.required, Validators.email]],
      password: ['', [Validators.required, Validators.minLength(6)]]
    });

    this.registerForm = this.fb.group({
      email: ['', [Validators.required, Validators.email]],
      password: ['', [Validators.required, Validators.minLength(6)]],
      confirmPassword: ['', Validators.required],
      acceptTerms: [false, Validators.requiredTrue]
    }, { validators: passwordMatchValidator });

    this.forgotPasswordForm = this.fb.group({
      email: ['', [Validators.required, Validators.email]]
    });
  }

  ngOnInit(): void {
    void this.loadVKScript();
    if (this.route.snapshot.queryParamMap.has('confirmed')) {
      this.toast.success('Email подтверждён. Теперь войдите в аккаунт.');
    }
    if (window.location.hash.includes('tgAuthResult=')) {
      this.checkTelegramHash();
    }
  }

  ngAfterViewInit() {
    // Если SDK уже в памяти (повторный вход на страницу) — дорисовываем виджет.
    if (window.VKIDSDK) {
      this.initVK();
    }
  }

  ngOnDestroy() {
    // Очистка при уничтожении компонента
    this.vkInitialized = false;
  }

  /**
   * VK SDK лежит локально в assets/vk-sdk (@vkid/sdk 2.6.10), а не на unpkg.com:
   * внешний CDN блокируется в РФ, и раньше синхронный <script> в <head>
   * подвешивал всю страницу до таймаута.
   * Загружаем асинхронно, один раз, с таймаутом и без бесконечных ретраев.
   */
  private loadVKScript(): Promise<void> {
    if (window.VKIDSDK) {
      this.initVK();
      return Promise.resolve();
    }

    if (this.vkScriptPromise) {
      return this.vkScriptPromise;
    }

    this.vkScriptPromise = new Promise<void>((resolve, reject) => {
      const existing = document.getElementById(this.vkScriptId) as HTMLScriptElement | null;
      const script = existing ?? document.createElement('script');

      const cleanup = () => {
        clearTimeout(timer);
        script.onload = null;
        script.onerror = null;
      };

      const fail = (error: Error) => {
        cleanup();
        // Не оставляем в DOM сломанный скрипт, иначе повторная
        // попытка загрузки уже не сработает.
        script.remove();
        reject(error);
      };

      const timer = window.setTimeout(() => {
        fail(new Error('VK SDK load timeout'));
      }, 10000);

      script.onload = () => {
        cleanup();
        console.log('VK SDK loaded');
        this.initVK();
        resolve();
      };
      script.onerror = () => {
        fail(new Error('VK SDK load failed'));
      };

      if (!existing) {
        script.id = this.vkScriptId;
        script.src = 'assets/vk-sdk/index.js';
        script.async = true;
        document.head.appendChild(script);
      }
    }).catch((error) => {
      // Не блокируем страницу: без VK SDK просто не будет кнопки VK.
      console.warn('VK ID недоступен:', error);
      this.vkScriptPromise = null;
    });

    return this.vkScriptPromise;
  }

  private initVK() {
    if (this.vkInitialized) {
      return;
    }

    if (!window.VKIDSDK) {
      console.warn('VK SDK не загрузился, виджет VK отключён');
      return;
    }

    // Проверяем, не инициализирован ли уже виджет
    const container = document.getElementById('vk-id-container');
    if (!container) {
      // Шаблон ещё не отрисован — попробуем из ngAfterViewInit.
      return;
    }
    if (container.children.length > 0) {
      this.vkInitialized = true;
      return; // Уже есть содержимое
    }

    this.vkInitialized = true;
    console.log('VK SDK loaded, initializing widget...');
    const VKID = window.VKIDSDK;

    try {
      VKID.Config.init({
        app: 54434160,
        redirectUrl: window.location.origin,
        responseMode: VKID.ConfigResponseMode.Callback,
        source: VKID.ConfigSource.LOWCODE,
        scope: 'vkid.personal_info email', // <--- Обязательно добавь это!
      });

      const oAuth = new VKID.OAuthList();

      oAuth.render({
        container: document.getElementById('vk-id-container'),
        oauthList: ['vkid', 'mail_ru', 'ok_ru'],
        styles: {
          borderRadius: 12,
        }
      })
        .on(VKID.WidgetEvents.ERROR, (error: any) => {
          console.error('VK ID Error:', error);
        })
        .on(VKID.OAuthListInternalEvents.LOGIN_SUCCESS, (payload: any) => {
          const code = payload.code;
          const deviceId = payload.device_id;

          console.log('OAuthListInternalEvents.LOGIN_SUCCESS - ', payload);

          VKID.Auth.exchangeCode(code, deviceId)
            .then(async (data: any) => {
              console.log('VK tokens received:', data);

              let extendedData = { ...data };

              try {
                // Пробуем получить данные пользователя через более стабильный метод
                // В SDK 2.x данные часто можно забрать через Auth.userInfo(accessToken)
                const userInfo = await VKID.Auth.userInfo(data.access_token);
                console.log('User info from Auth:', userInfo);

                extendedData.firstName = userInfo.first_name || userInfo.user?.first_name;
                extendedData.lastName = userInfo.last_name || userInfo.user?.last_name;
                extendedData.avatarUrl = userInfo.avatar || userInfo.user?.avatar;
              } catch (userError) {
                console.warn('Failed to get user info via Auth.userInfo:', userError);
              }

              this.handleVKLogin(extendedData);
            })
            .catch((error: any) => console.error('VK exchange error:', error));
        });

      console.log('VK ID widget rendered');
    } catch (e) {
      console.error('VK init error:', e);
    }
  }

  private handleVKLogin(data: any) {
    // Обработка успешного входа через VK
    console.log('Handle VK login:', data);

    // Отправляем полученный id_token или access_token на бэкенд
    this.authService.verifyVkToken(data).subscribe({
      next: (res) => {
        this.isLoading = false;
        localStorage.setItem('auth_token', res.token);
        localStorage.setItem('userId', res.user_id);
        //this.router.navigate(['/profile']);
        window.location.href = '/profile';
      },
      error: (err) => {
        this.isLoading = false;
        console.error('Ошибка верификации VK:', err);
      }
    });

    //this.authService.socialLogin('vk', data).subscribe;

    //this.authService.socialLogin('vk', data).subscribe({
    //  next: (res) => {
    //    this.isLoading = false;
    //    this.router.navigate(['/profile']);
    //  },
    //  error: (err) => {
    //    this.isLoading = false;
    //    console.error(err);
    //  }
    //});
  }

  switchTab(tab: 'login' | 'register' | 'forgot'): void {
    this.activeTab = tab;
    if (tab === 'register') {
      this.trackRegistrationGoal('registration_start');
    }
    if (tab === 'forgot') {
      const email = this.loginForm.get('email')?.value || '';
      this.forgotPasswordForm.patchValue({ email });
    }
  }

  onForgotPassword(): void {
    if (this.forgotPasswordForm.invalid) {
      this.forgotPasswordForm.markAllAsTouched();
      return;
    }

    this.isLoading = true;
    const { email } = this.forgotPasswordForm.value;
    this.authService.forgotPassword(email).subscribe({
      next: (response) => {
        this.isLoading = false;
        this.toast.success(response?.message || 'Если аккаунт с таким email существует, мы отправили ссылку для восстановления пароля.');
        this.switchTab('login');
      },
      error: (error) => {
        this.isLoading = false;
        console.error('Ошибка восстановления пароля:', error);
        this.toast.error('Не удалось отправить ссылку. Попробуйте позже.');
      }
    });
  }

  onLogin(): void {
    if (this.loginForm.valid) {
      this.isLoading = true;
      const { email, password } = this.loginForm.value;
      this.authService.login(email, password).subscribe({
        next: () => {
          this.isLoading = false;
          console.log('Успешный вход');
          setTimeout(() => this.router.navigate(['/profile']), 500);          
        },
        error: (error) => {
          this.isLoading = false;
          console.error('Ошибка входа:', error);
          const message = error?.error?.message || 'Не удалось войти. Попробуйте ещё раз.';
          this.toast.error(message);
        }
      });
    }
  }

  onRegister(): void {
    if (this.registerForm.valid) {
      this.isLoading = true;
      this.registerErrorMessage = null;
      this.trackRegistrationGoal('registration_submit');
      const { email, password, website } = this.registerForm.value;
      const normalizedEmail = email.trim();
      this.authService.register(normalizedEmail, password, website || '', this.registerFormStartedAt).subscribe({
        next: (response: any) => {
          if (response.success ?? response.Success) {
            this.registerErrorMessage = null;
            this.trackRegistrationGoal('registration_created');
            this.toast.success(response.message || 'Аккаунт создан. Проверьте почту и подтвердите email.');
            this.authService.login(normalizedEmail, password, '/profile').subscribe({
              next: () => {
                this.isLoading = false;
              },
              error: (loginError) => {
                this.isLoading = false;
                console.error('Автовход после регистрации не удался:', loginError);
                this.switchTab('login');
                this.loginForm.patchValue({ email: normalizedEmail });
              }
            });
          } else {
            this.isLoading = false;
            const message = response.message || 'Не удалось создать аккаунт. Попробуйте позже.';
            this.toast.error(message);
            this.registerErrorMessage = message;
          }
        },
        error: (error) => {
          this.isLoading = false;
          console.error('Ошибка регистрации:', error);
          this.trackRegistrationGoal(error?.error?.accountCreated ? 'registration_email_failed' : 'registration_failed');
          const isNetworkError = error?.status === 0 || error?.name === 'TypeError' || /failed to fetch|networkerror|load failed/i.test(String(error?.error?.message ?? error?.message ?? ''));
          const serverMessage = typeof error?.error?.message === 'string' ? error.error.message : '';
          const message = (isNetworkError && !error?.error?.accountCreated)
            ? 'Не удалось связаться с сервером. Проверьте интернет-соединение и попробуйте ещё раз.'
            : (serverMessage || 'Не удалось завершить регистрацию. Попробуйте ещё раз.');
          this.toast.error(message);
          if (error?.error?.accountCreated || isNetworkError) {
            this.registerErrorMessage = message;
          }
        }
      });
    }
  }

  private trackRegistrationGoal(goal: string): void {
    const metrika = (window as any).ym;
    if (typeof metrika === 'function') {
      metrika(114378944, 'reachGoal', goal);
    }
  }

  GoogleLogin(event: any): void {
    event.preventDefault();
    const url = `${this.baseUrl}/oauth/google/login`;
    console.log(url);
    const popup = window.open(
      url,
      'OAuthPopup',
      'width=600,height=700'
    );

    if (!popup) {
      this.toast.error('Разрешите всплывающие окна для входа через Google');
    }
  }

  // Telegram Login Widget
  telegramLogin(): void {
    console.log('telegramLogin()');
    // Генерируем уникальный state для защиты от CSRF
    const state = this.generateCSRFToken();
    sessionStorage.setItem('telegram_auth_state', state);

    // Формируем URL для Telegram OAuth
    const params = new URLSearchParams({
      auth_url: this.authTelUrl,
      bot_id: '8220602308',
      embed: '1',
      origin: window.location.origin,
      request_access: 'write',      
      state: state
    });

    //console.log('https://oauth.telegram.org/auth?', params.toString());

    // Открываем в отдельном окне (как у Google)
    const tgURL = `https://oauth.telegram.org/auth?${params.toString()}`;
    console.log(tgURL);
    

    // Подписываемся на событие ответа от окна
    const handleMessage = (event: MessageEvent) => {
      // Проверка безопасности: только с вашего домена
      if (event.origin !== window.location.origin) return;

      if (event.data.type === 'TG_AUTH_SUCCESS') {
        const authResponse = event.data.data;
        console.log('Данные получены из попапа:', authResponse);

        // Вызываем ваш метод завершения авторизации (сохранение токена и т.д.)
        this.authService.handleAuth(authResponse, authResponse.userId);

        window.removeEventListener('message', handleMessage);
      }

      if (event.data.type === 'TG_AUTH_ERROR') {
        this.toast.error('Ошибка авторизации через Telegram');
        window.removeEventListener('message', handleMessage);
      }
    };

    window.addEventListener('message', handleMessage);

    const popup = window.open(tgURL,
      'TelegramAuth',
      'width=600,height=700,scrollbars=yes'
    );

    if (!popup) {
      console.error("Popup заблокирован браузером!");
      alert("Разрешите всплывающие окна для этого сайта");
    } else {
      console.log("Popup открыт, url:", tgURL);
    }

    // Проверяем закрытие popup
    //const checkClosed = setInterval(() => {
    //  if (popup?.closed) {
    //    clearInterval(checkClosed);
    //    this.isLoading = false;
    //  }
    //}, 1000);
  }

  private checkTelegramHash(val: string = '') {
    console.log('checkTelegramHash called, hash:', window.location.hash);
    console.log('window.opener:', window.opener);

    const hash = window.location.hash;
    if (hash.includes('tgAuthResult=')) {
      console.log('Found tgAuthResult in hash');
      const base64Data = hash.split('tgAuthResult=')[1];
      try {
        const userData = JSON.parse(atob(base64Data));
        console.log('Parsed userData:', userData);

        if (window.opener) {
          console.log('Sending message to opener and closing');
          window.opener.postMessage({ type: 'TG_AUTH_SUCCESS', payload: userData }, window.location.origin);
          window.close();
        } else {
          console.log('No opener, handling auth directly');
          this.authService.handleAuth(userData, userData.id);
        }
      } catch (e) {
        console.error('Ошибка парсинга TG данных', e);
      }
    } else {
      console.log('No tgAuthResult in hash');
    }
  }

  private generateCSRFToken(): string {
    return Array.from(crypto.getRandomValues(new Uint8Array(32)))
      .map(b => b.toString(16).padStart(2, '0'))
      .join('');
  }

  // Геттеры для удобного доступа к контролам
  get loginEmail() { return this.loginForm.get('email'); }
  get loginPassword() { return this.loginForm.get('password'); }
  get registerName() { return this.registerForm.get('name'); }
  get registerEmail() { return this.registerForm.get('email'); }
  get registerPassword() { return this.registerForm.get('password'); }
  get confirmPassword() { return this.registerForm.get('confirmPassword'); }
}
