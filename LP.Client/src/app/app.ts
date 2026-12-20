import { Component, Inject, inject, OnDestroy, OnInit } from '@angular/core';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { ReactiveFormsModule } from '@angular/forms';
import { FotoScrollComponent } from './foto/foto-scroll-component';
import { BottomNavComponent } from './common/bottom-nav.component';
import { BackCollageComponent } from './common/background-collage.component';
import { AuthService } from './services/AuthService';
import { UserStatusService } from './services/UserStatusService';
import { ChatService } from './services/ChatService';
import { NavigationService } from './services/NavigationService';
import { filter, Subscription } from 'rxjs';
import { HttpClient } from "@angular/common/http";
import { API_BASE_URL } from './app.config';
import { SeoConfig, SeoService } from './services/SeoService';
import { SplashScreenComponent } from './splash/splash.component';
import { AppIconComponent } from './common/app-icon.component';


@Component({
  selector: 'app-root',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    RouterOutlet,
    RouterModule,
    //UserProfile,
    BottomNavComponent,
    FotoScrollComponent,
    BackCollageComponent,
    SplashScreenComponent,
    AppIconComponent
  ],
  //schemas: [CUSTOM_ELEMENTS_SCHEMA], // ✅ Add this
  templateUrl: './app.html',
  styleUrl: './app.scss'
})

export class App implements OnInit, OnDestroy {
  protected title = 'tmp-standalone';
  caption = 'made4love';
  userId: string | null = null;
  isLoading = false;
  isMobile = false;

  /** Стартовый splash внутри app-root: показывается поверх приложения,
      пока оно делает первый рендер. Коллаж по бокам при этом виден. */
  showBootSplash = true;
  private bootSplashTimer?: number;

  // === НАСТРОЙКИ РЕЖИМА РАЗРАБОТКИ ===
  isDevelopmentMode = false; //localStorage.getItem('is_admin') !== 'true'
  launchDate = new Date(2026, 2, 16); // 8 марта 2026
  // ===================================

  private channel = new BroadcastChannel('auth-channel');
  private subscription?: Subscription;
  private routeSeoSubscription?: Subscription;
  private vkCallbackHandled = false;

  userStatusService = inject(UserStatusService);
  chatService = inject(ChatService);

  private router = inject(Router);
  private seoService = inject(SeoService);
  get isHomeRoute(): boolean {
    return this.router.url === '/' || this.router.url === '/auth';
  }

  constructor(
    private authService: AuthService,
    private navService: NavigationService,
    private http: HttpClient,
    @Inject(API_BASE_URL) private baseURL: string
  ) { }

  ngOnInit() {
    this.handleVkRedirectIfNeeded();

    // Плавно убираем стартовый splash после первого рендера приложения.
    this.bootSplashTimer = window.setTimeout(() => {
      this.showBootSplash = false;
    }, 700);

    this.updateSeoForCurrentRoute();
    this.routeSeoSubscription = this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe(() => this.updateSeoForCurrentRoute());

    if (this.isDevelopmentMode) {
      return;
    }

    this.isMobile = window.innerWidth <= 768 || /Android|webOS|iPhone|iPad|iPod|BlackBerry|IEMobile|Opera Mini/i.test(navigator.userAgent);

    this.channel.addEventListener('message', (event) => {
      if (event.data.type === 'oauth-done') {
        const { code, userId } = event.data.payload;
        console.warn(event.data);
        //setTimeout(function () {
        //  console.log("Этот текст появится через 1 секунду!");
        //  window.location.href = "/profile";
        //}, 300000);
        //this.router.navigate(['/']);

        this.authService.handleAuth(code, userId);
      }
    });
    
    // Load user ID on app startup
    this.authService.loadUserId();    

    // Subscribe to userId changes
    this.subscription = this.authService.userId$.subscribe(userId => {
      this.userId = userId;

      if (!userId) {
        return;
      }

      // Инициализация статусов и чатов выполняется один раз после авторизации.
      // Оба сервиса сами защищены от повторных подключений.
      void this.userStatusService.connect(userId);
      void this.chatService.loadChats();
    });
  }

  /**
   * VK ID с mode=Redirect возвращает код на зарегистрированный redirect_uri
   * (корень сайта). Виджет на /auth в этом случае уже не получает событие
   * LOGIN_SUCCESS, поэтому обмениваем код здесь.
   */
  private handleVkRedirectIfNeeded(): void {
    const params = new URLSearchParams(window.location.search);
    const code = params.get('code');
    // device_id в ответе VK ID есть даже когда пустой — он отличает этот callback
    // от других OAuth-потоков, которые тоже присылают параметр code.
    if (!code || !params.has('device_id') || this.vkCallbackHandled) {
      return;
    }

    this.vkCallbackHandled = true;
    const deviceId = params.get('device_id') || undefined;
    // Код одноразовый: убираем его из адреса до обмена, чтобы F5 не повторил запрос.
    history.replaceState({}, document.title, window.location.pathname + window.location.hash);

    this.loadVkSdk()
      .then(() => {
        const VKID = (window as any).VKIDSDK;
        VKID.Config.init({
          app: 54434160,
          redirectUrl: window.location.origin,
          responseMode: VKID.ConfigResponseMode.Callback,
          source: VKID.ConfigSource.LOWCODE,
          scope: 'vkid.personal_info email',
          mode: VKID.ConfigAuthMode.Redirect
        });

        return VKID.Auth.exchangeCode(code, deviceId).then(async (tokens: any) => {
          const data = { ...tokens };
          try {
            const userInfo = await VKID.Auth.userInfo(tokens.access_token);
            data.firstName = userInfo.first_name || userInfo.user?.first_name;
            data.lastName = userInfo.last_name || userInfo.user?.last_name;
            data.avatarUrl = userInfo.avatar || userInfo.user?.avatar;
          } catch (userError) {
            console.warn('Failed to get user info via Auth.userInfo:', userError);
          }
          return data;
        });
      })
      .then((data) => this.authService.completeVkLogin(data))
      .catch((error) => console.error('VK redirect auth error:', error));
  }

  private loadVkSdk(): Promise<void> {
    if ((window as any).VKIDSDK) {
      return Promise.resolve();
    }

    const scriptId = 'vk-sdk-script';
    const existing = document.getElementById(scriptId) as HTMLScriptElement | null;
    if (existing) {
      return new Promise((resolve, reject) => {
        existing.addEventListener('load', () => resolve(), { once: true });
        existing.addEventListener('error', () => reject(new Error('VK SDK load failed')), { once: true });
      });
    }

    return new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.id = scriptId;
      script.src = 'assets/vk-sdk/index.js';
      script.async = true;
      script.onload = () => resolve();
      script.onerror = () => reject(new Error('VK SDK load failed'));
      document.head.appendChild(script);
    });
  }

  logout(): void {
    this.chatService.reset();
    this.userStatusService.reset();
    this.authService.logout();
  }

  ngOnDestroy(): void {
    if (this.bootSplashTimer) {
      clearTimeout(this.bootSplashTimer);
    }
    this.subscription?.unsubscribe();
    this.routeSeoSubscription?.unsubscribe();
    this.channel.close();
  }

  private updateSeoForCurrentRoute(): void {
    let route = this.router.routerState.snapshot.root;
    while (route.firstChild) route = route.firstChild;

    // Страницы, которые выставляют мета-теги сами после загрузки данных
    // (например, карточка события), нельзя перезаписывать значениями по умолчанию.
    if (route.data['dynamicSeo'] === true) {
      return;
    }

    const path = this.router.url.split(/[?#]/, 1)[0] || '/';
    const canonicalPath = route.data['canonical'] as string | undefined;
    const seo = route.data['seo'] as SeoConfig | undefined;

    this.seoService.updateMetaTags({
      ...seo,
      url: canonicalPath || path,
      robots: route.data['indexable'] === true ? 'index,follow' : 'noindex,nofollow'
    });
  }
}
