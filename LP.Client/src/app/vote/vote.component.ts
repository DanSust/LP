import {
  Component,
  inject,
  signal,
  computed,
  OnInit,
  Inject,
  effect,
  ViewChild,
  ElementRef,
  AfterViewInit
} from '@angular/core';
import { CommonModule, Location } from '@angular/common';
import { ProfileService, VoteAgeFilter } from './vote.service';
import { Profile } from './vote.model';
import { ActivatedRoute, Router } from '@angular/router';
import { API_BASE_URL } from './../app.config';
import { HttpClient } from '@angular/common/http';
import { ChatService, Chat } from '../services/ChatService';
import { ToastService } from '../common/toast.service';
import { NavigationService } from '../services/NavigationService';
import { AuthService } from '../services/AuthService';
import { RatingComponent } from '../../app/user/rating/user-rating.component';
import { getAgeWord } from './../common/usefull.utils';
import { Observable, Subscription } from 'rxjs';
import { SplashScreenComponent } from './../splash/splash.component';
import { PageStateService } from '../services/PageStateService';
import { PhotoIconTheme, photoIconClass, pickIconTheme } from '../common/photo-icon-theme';
import { UserStatusService } from '../services/UserStatusService';
import { MeetingRouteComponent } from '../meeting-route/meeting-route.component';

import { AppIconComponent } from '../common/app-icon.component';
interface ExitingProfile {
  id: string;
  name: string;
  photoUrl: string;
  direction: 'left' | 'right';
}

@Component({
  selector: 'vote-cards',
  standalone: true,
  imports: [CommonModule, RatingComponent, SplashScreenComponent,
    AppIconComponent, MeetingRouteComponent
  ],
  templateUrl: './vote.component.html',
  styleUrls: ['./vote.component.scss']
})
export class VoteComponent implements OnInit, AfterViewInit {
  @ViewChild('activePhotoContainer') photoContainer!: ElementRef<HTMLDivElement>;

  chatService = inject(ChatService);
  authService = inject(AuthService);
  pageStateService = inject(PageStateService);
  userStatusService = inject(UserStatusService);

  userId?: string = '';
  imageLoaded = signal(false);

  profileService = inject(ProfileService);
  profiles = this.profileService.profiles;

  // Улетающий профиль
  exitingProfile = signal<ExitingProfile | null>(null);

  // Состояние анимации
  isAnimating = signal(false);
  exitDelta = signal(0); // Смещение для улетающей карты

  currentPhotoIndex = signal(0);
  overlayTheme = signal<PhotoIconTheme | null>(null);

  // Drag состояние для ручного свайпа
  dragDelta = signal(0);
  isDragging = signal(false);
  cameFromSearch = signal(false);

  isFullscreen = signal(false);
  isClick = signal(false);

  /** Детали уже открыты — подсказка больше не нужна, пока не вернёмся наверх. */
  detailsReached = signal(false);
  /** Подсказка мигнула 3 раза и убралась (до следующей анкеты). */
  hintFinished = signal(false);
  private lastBookmarkProfileId = '';

  /** Просмотр своей анкеты через «Как меня видят другие» — действия недоступны. */
  isSelfPreview = signal(false);

  // Временный фикс: идёт изменение пола/имени для текущей анкеты
  isFixingProfile = signal(false);

  // Взаимный лайк: показываем фирменный splash поверх карточек.
  matchProfileId = signal<string | null>(null);
  matchProfileName = signal<string | null>(null);
  meetingRoutePartnerId = signal<string | null>(null);
  meetingRoutePartnerName = signal<string | null>(null);
  matchProfileHref = computed(() => {
    const id = this.matchProfileId();
    return id ? `/vote/${id}` : null;
  });

  toggleFullscreen(): void {
    //console.log('toggleFullscreen');
    this.isFullscreen.update(v => !v);
  }

  private readonly SWIPE_THRESHOLD = 350;
  private readonly LOAD_THRESHOLD = 3;
  private readonly BATCH_SIZE = 5;
  private readonly ANIMATION_DURATION = 500;

  getAgeWord = getAgeWord;

  /** Онлайн-статус пользователя из чата (SignalR). */
  isOnline(profileId: string): boolean {
    return !!profileId && this.userStatusService.onlineUsers().has(profileId);
  }

  /** Плавно прокрутить активную карточку к блоку с подробной информацией. */
  scrollToDetails(event: Event): void {
    event.stopPropagation();

    const card = this.photoContainer?.nativeElement?.querySelector('.active-card') as HTMLElement | null;
    const details = card?.querySelector('.details-wrapper') as HTMLElement | null;
    if (!card || !details) return;

    const top = details.getBoundingClientRect().top
      - card.getBoundingClientRect().top
      + card.scrollTop;

    this.detailsReached.set(true);
    this.hintFinished.set(true);
    card.scrollTo({ top, behavior: 'smooth' });
  }

  /** Показывать подсказку только в начале карточки. */
  onCardScroll(event: Event): void {
    const card = event.target as HTMLElement;
    const reached = card.scrollTop > 40;
    this.detailsReached.set(reached);
    if (reached) this.hintFinished.set(true);
  }

  /** Анимация мигания закончена — убираем подсказку из DOM. */
  onHintAnimationEnd(): void {
    this.hintFinished.set(true);
  }

  /** Есть ли у профиля данные, которые стоит показывать в блоке «Детали». */
  hasProfileDetails(profile: Profile): boolean {
    return !!(
      profile.city ||
      profile.height ||
      profile.weight ||
      profile.zodiac ||
      profile.description ||
      (profile.interests && profile.interests.length > 0)
    );
  }

  /** Берём более узкий возрастной фильтр из /search; иначе сервер использует анкету. */
  private getAgeFilter(): VoteAgeFilter | undefined {
    const filters = this.pageStateService.getState('search')?.filters;
    const ageMin = Number(filters?.ageMin);
    const ageMax = Number(filters?.ageMax);

    const result: VoteAgeFilter = {};
    if (Number.isFinite(ageMin) && ageMin >= 18 && ageMin <= 100) {
      result.ageMin = ageMin;
    }
    if (Number.isFinite(ageMax) && ageMax >= 18 && ageMax <= 100) {
      result.ageMax = ageMax;
    }

    if (!result.ageMin && !result.ageMax) return undefined;
    if (result.ageMin && result.ageMax && result.ageMin > result.ageMax) return undefined;
    return result;
  }

  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private base: string,
    private router: Router,
    private route: ActivatedRoute,
    private toast: ToastService,
    private navService: NavigationService,
    private location: Location
  ) {
    //console.log('🏗️ VoteComponent создан');
    this.userId = this.route.snapshot.paramMap.get('id') ?? undefined;

    effect(() => {
      const count = this.profiles().length;
      // Подгружаем заранее, чтобы следующий профиль был готов
      if (count < this.LOAD_THRESHOLD + 1 && !this.userId) {
        console.log(`Осталось ${count} профилей, подгружаем...`);
        this.profileService.loadMoreProfiles(this.BATCH_SIZE, this.getAgeFilter());
      }
    });

    // Новая анкета — закладка снова актуальна, скролл активной карточки наверх
    effect(() => {
      const id = this.profiles()[0]?.id ?? '';
      if (!id || id === this.lastBookmarkProfileId) return;
      this.lastBookmarkProfileId = id;
      this.detailsReached.set(false);
      this.hintFinished.set(false);
      const card = this.photoContainer?.nativeElement?.querySelector('.active-card') as HTMLElement | null;
      if (card && card.scrollTop > 0) card.scrollTop = 0;
    });

    // Запоминаем текущий профиль ленты /vote (одиночный просмотр /vote/:id не меняет позицию ленты).
    effect(() => {
      if (this.isDestroyed || this.userId) return;
      this.profileService.saveCurrentProfileId(this.profiles()[0]?.id ?? null);
    });
  }

  private isDestroyed = false;

  private routeSub?: Subscription;
  ngOnInit(): void {   
    // 🔥 Подписываемся на изменения параметров маршрута
    this.routeSub = this.route.paramMap.subscribe(params => {
      const newUserId = params.get('id') ?? undefined;
      //console.log('Route params changed:', newUserId);      
      console.log('history:', this.navService.getPreviousUrl());

      this.resetState();

      this.userId = newUserId;
      const applySelfPreview = (ownId: string | null) => {
        this.isSelfPreview.set(
          !!newUserId && !!ownId && newUserId.toLowerCase() === ownId.toLowerCase()
        );
      };
      const cachedId = this.authService.getCachedUserId();
      if (newUserId && !cachedId) {
        // Кэш может быть пустым при прямом переходе — уточняем свой id у сервера.
        this.http.get<{ userId?: string }>(`${this.base}/Users/cookies`, { withCredentials: true })
          .subscribe({
            next: response => applySelfPreview(response?.userId ?? null),
            error: () => applySelfPreview(null)
          });
      } else {
        applySelfPreview(cachedId);
      }
      this.currentPhotoIndex.set(0);
      this.overlayTheme.set(null);
      this.isFullscreen.set(false);
      this.dragDelta.set(0);
      this.isDragging.set(false);

      const fromSearchOrChat = this.navService.cameFrom('/search')
        || this.navService.cameFrom('/chat');
      if (fromSearchOrChat) {
        this.profileService.clearCurrentProfileId();
      }

      if (this.userId) {
        this.profileService.loadProfile(this.userId);
        this.cameFromSearch.set(this.navService.cameFrom('/search')
          || this.navService.cameFrom('/match')
          || this.navService.cameFrom('/scroll')
          || this.navService.cameFrom('/chat'));
      } else {
        const restoredId = fromSearchOrChat ? null : this.profileService.getCurrentProfileId();
        this.profileService.loadProfiles(
          restoredId ? this.BATCH_SIZE : 1,
          this.getAgeFilter(),
          restoredId
        );
      }
    });
    scroll(0, 0);
  }

  ngOnDestroy(): void {
    this.isDestroyed = true;
    this.routeSub?.unsubscribe();
    this.swipeAbort?.abort();
    this.swipeAbort = undefined;
    this.resetState();
  }

  ngAfterViewInit(): void {
    this.waitForElement();
  }

  private resetState(): void {
    // Сброс всех сигналов состояния
    this.currentPhotoIndex.set(0);
    this.overlayTheme.set(null);
    this.isFullscreen.set(false);
    this.dragDelta.set(0);
    this.isDragging.set(false);
    this.exitingProfile.set(null);
    this.isAnimating.set(false);
    this.exitDelta.set(0);
    this.imageLoaded.set(false);
    this.detailsReached.set(false);
    this.hintFinished.set(false);
    this.lastBookmarkProfileId = '';
    this.pointerId = null;
    this.dragLocked = null;
    this.matchProfileId.set(null);
    this.matchProfileName.set(null);

    // Очистка профилей — ключевой момент!
    this.profileService.clearProfiles();
  }

  private waitForElement(): void {
    if (this.userId) return;
    const checkInterval = setInterval(() => {
      if (this.photoContainer?.nativeElement) {
        clearInterval(checkInterval);
        this.setupSwipeGestures();
      }
    }, 100);
    setTimeout(() => clearInterval(checkInterval), 5000);
  }

  goBackToSearch(): void {
    //this.router.navigate(['/search']);
    if (window.history.length > 1) {
      this.location.back();
    } else {
      this.router.navigate(['/search']);
    }
  }

  private readonly DRAG_ACTIVATION_THRESHOLD = 10;
  private readonly VELOCITY_THRESHOLD = 0.55; // px/ms

  private swipeAbort?: AbortController;
  private pointerId: number | null = null;
  private dragStartX = 0;
  private dragStartY = 0;
  private dragStartTime = 0;
  private dragLocked: 'horizontal' | 'vertical' | null = null;

  private getSwipeThreshold(): number {
    const width = this.photoContainer?.nativeElement?.offsetWidth || window.innerWidth;
    return Math.max(120, width * 0.28);
  }

  // === SWIPE GESTURES ===
  private setupSwipeGestures(): void {
    if (this.swipeAbort) return; // уже настроено
    const element = this.photoContainer?.nativeElement;
    if (!element) return;

    const isFinePointer = window.matchMedia('(pointer: fine)').matches && !('ontouchstart' in window);
    const shouldIgnoreEvent = (e: Event): boolean => {
      const target = e.target as HTMLElement | null;
      if (!target) return false;
      if (target.closest('.bottom-nav') || target.closest('app-bottom-nav')) return true;
      if (target.closest('.mat-mdc-menu-panel') || target.closest('.cdk-overlay-container')) return true;
      if (target.closest('.card-actions') || target.closest('.self-preview-bar')) return true;
      if (target.closest('button, a, input, textarea, select, [role="button"]')) return true;
      return false;
    };

    const abort = new AbortController();
    const { signal } = abort;
    this.swipeAbort = abort;

    const finishPointer = (pointerId: number): boolean => {
      if (this.pointerId !== pointerId) return false;
      this.pointerId = null;
      return true;
    };

    element.addEventListener('pointerdown', (e: PointerEvent) => {
      if (isFinePointer && e.pointerType === 'mouse') return;
      if (e.button !== 0) return;
      if (shouldIgnoreEvent(e)) return;
      if (this.isFullscreen()) return;
      if (this.isAnimating() || this.exitingProfile()) return;
      if (!this.profiles()[0]) return;

      this.pointerId = e.pointerId;
      this.dragStartX = e.clientX;
      this.dragStartY = e.clientY;
      this.dragStartTime = performance.now();
      this.dragLocked = null;
      this.dragDelta.set(0);
      // Pointer capture берём только после горизонтального lock, чтобы не ломать вертикальный скролл.
    }, { signal, passive: true });

    element.addEventListener('pointermove', (e: PointerEvent) => {
      if (this.pointerId !== e.pointerId) return;
      if (this.isAnimating() || this.exitingProfile() || this.isFullscreen()) return;

      const dx = e.clientX - this.dragStartX;
      const dy = e.clientY - this.dragStartY;

      if (!this.dragLocked) {
        if (Math.abs(dx) < this.DRAG_ACTIVATION_THRESHOLD && Math.abs(dy) < this.DRAG_ACTIVATION_THRESHOLD) return;
        this.dragLocked = Math.abs(dx) >= Math.abs(dy) ? 'horizontal' : 'vertical';
        if (this.dragLocked === 'horizontal') {
          this.isDragging.set(true);
          try { element.setPointerCapture(e.pointerId); } catch { /* noop */ }
        }
      }

      if (this.dragLocked !== 'horizontal') return;
      this.dragDelta.set(dx);
      e.preventDefault();
    }, { signal, passive: false });

    const endDrag = (e: PointerEvent) => {
      if (!finishPointer(e.pointerId)) return;
      if (this.dragLocked !== 'horizontal') {
        this.dragLocked = null;
        this.isDragging.set(false);
        this.dragDelta.set(0);
        return;
      }

      const dx = e.clientX - this.dragStartX;
      const dt = Math.max(1, performance.now() - this.dragStartTime);
      const velocityX = dx / dt;
      const threshold = this.getSwipeThreshold();
      const shouldCommit = Math.abs(dx) > threshold || Math.abs(velocityX) > this.VELOCITY_THRESHOLD;

      this.isDragging.set(false);
      this.dragLocked = null;
      this.dragDelta.set(0);

      if (shouldCommit && Math.abs(dx) > 0) {
        const direction = dx > 0 ? 'right' : 'left';
        if (direction === 'right') this.onLikeClick();
        else this.onDislikeClick();
      }
    };

    element.addEventListener('pointerup', endDrag, { signal, passive: true });
    element.addEventListener('pointercancel', (e: PointerEvent) => {
      if (!finishPointer(e.pointerId)) return;
      this.dragLocked = null;
      this.isDragging.set(false);
      this.dragDelta.set(0);
    }, { signal, passive: true });
  }

  // vote.component.ts — замените setupClickDelegation на это:

  //private setupClickDelegation(): void {
  //  setTimeout(() => {
  //    const wrapper = this.photoContainer?.nativeElement;
  //    if (!wrapper) {
  //      console.error('photoContainer not found');
  //      return;
  //    }

  //    const img = wrapper.querySelector('.card-photo');
  //    if (!img) {
  //      console.error('img not found');
  //      return;
  //    }

  //    console.log('Setting up click on img:', img);

  //    // Удаляем старые обработчики если есть
  //    const newImg = img.cloneNode(true);
  //    img.parentNode?.replaceChild(newImg, img);

  //    // Вешаем клик на новый img
  //    newImg.addEventListener('click', (e: Event) => {
  //      console.log('IMG CLICKED!');
  //      e.stopPropagation();
  //      e.preventDefault();
  //      this.toggleFullscreen();
  //    });

  //    // Также вешаем на wrapper как fallback
  //    wrapper.addEventListener('click', (e: Event) => {
  //      const target = e.target as HTMLElement;
  //      // Если клик был по img, уже обработали выше
  //      if (target.tagName === 'IMG') return;

  //      // Игнорируем кнопки
  //      if (target.closest('button')) return;

  //      console.log('WRAPPER CLICKED');
  //      this.toggleFullscreen();
  //    });

  //  }, 100);
  //}

  //private setupPhotoClick(): void {
  //  const wrapper = this.photoContainer?.nativeElement;
  //  if (!wrapper) return;

  //  let startX = 0;
  //  let startY = 0;
  //  let startTime = 0;
  //  let isMoved = false;

  //  const handleStart = (clientX: number, clientY: number) => {
  //    startX = clientX;
  //    startY = clientY;
  //    startTime = Date.now();
  //    isMoved = false;
  //  };

  //  const handleMove = (clientX: number, clientY: number) => {
  //    const deltaX = Math.abs(clientX - startX);
  //    const deltaY = Math.abs(clientY - startY);
  //    if (deltaX > 10 || deltaY > 10) {
  //      isMoved = true;
  //    }
  //  };

  //  const handleEnd = (e: Event) => {
  //    const duration = Date.now() - startTime;

  //    // Это клик если: не двигали И быстро (менее 300ms)
  //    if (!isMoved && duration < 300) {
  //      e.stopPropagation();
  //      e.preventDefault();
  //      this.toggleFullscreen();
  //    }
  //  };

  //  // Mouse events
  //  wrapper.addEventListener('mousedown', (e: MouseEvent) => {
  //    handleStart(e.clientX, e.clientY);
  //  });

  //  wrapper.addEventListener('mousemove', (e: MouseEvent) => {
  //    handleMove(e.clientX, e.clientY);
  //  });

  //  wrapper.addEventListener('mouseup', (e: MouseEvent) => {
  //    handleEnd(e);
  //  });

  //  // Touch events — используем touch-action: none в CSS уже есть
  //  wrapper.addEventListener('touchstart', (e: TouchEvent) => {
  //    handleStart(e.touches[0].clientX, e.touches[0].clientY);
  //  }, { passive: true });

  //  wrapper.addEventListener('touchmove', (e: TouchEvent) => {
  //    handleMove(e.touches[0].clientX, e.touches[0].clientY);
  //  }, { passive: true });

  //  wrapper.addEventListener('touchend', (e: TouchEvent) => {
  //    handleEnd(e);
  //  });
  //}

  onPhotoClick(event: MouseEvent): void {
    if (this.isDragging() || this.dragDelta() !== 0) {
      //console.log('Ignored: dragging');
      return;
    }

    const target = event.target as HTMLElement;
    if (target.closest('.photo-arrow') ||
      target.closest('.photo-indicators') ||
      target.closest('.back-btn') ||      
      target.closest('button')) {
      //console.log('Ignored: clicked on button');
      return;
    }

    //console.log('Photo clicked, current fullscreen state:', this.isFullscreen());
    this.toggleFullscreen();
    //console.log('New fullscreen state:', this.isFullscreen());

    // Принудительно применяем изменение detection
    // иногда Angular не ловит изменения сигнала
    setTimeout(() => {
      // Свой просмотр не должен попадать в список «Гости».
      if (this.isFullscreen() && !this.isSelfPreview())
        this.profileService.addViewed(this.profiles()[0].id);
    }, 0);
  }

  private startX = 0;

  // === SWIPE LOGIC ===

  performSwipe(direction: 'left' | 'right', needSwipe: boolean = true): void {
    if (this.isAnimating() || this.exitingProfile()) return;
    const profile = this.profiles()[0];
    if (!profile) return;

    // 1. Замораживаем текущий профиль для анимации вылета.
    this.exitingProfile.set({
      id: profile.id,
      name: profile.name,
      photoUrl: profile.photoUrls?.[this.currentPhotoIndex()]?.path ?? '',
      direction
    });

    // 2. Удаляем из списка - следующий профиль становится profiles()[0].
    this.profileService.removeTopProfile(direction === 'right', needSwipe);
    this.currentPhotoIndex.set(0);
    this.overlayTheme.set(null);
    this.imageLoaded.set(false);
    this.dragDelta.set(0);
    this.isDragging.set(false);

    // 3. Анимируем вылет. Завершение берём из animation.finished (без таймера).
    this.isAnimating.set(true);
    const width = this.photoContainer?.nativeElement?.offsetWidth || window.innerWidth;
    const exitX = direction === 'right' ? width + 140 : -(width + 140);
    this.exitDelta.set(exitX);

    const finish = () => {
      this.isAnimating.set(false);
      this.exitingProfile.set(null);
      this.exitDelta.set(0);
    };

    requestAnimationFrame(() => {
      const exitEl = this.photoContainer?.nativeElement?.querySelector('.exit-photo') as HTMLElement | null;
      const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
      if (exitEl && typeof exitEl.animate === 'function' && !reduceMotion) {
        const rotate = exitX * 0.05;
        const anim = exitEl.animate(
          [
            { transform: 'translateX(0px) rotate(0deg)', opacity: 1 },
            { transform: `translateX(${exitX}px) rotate(${rotate}deg)`, opacity: 0.85 }
          ],
          { duration: this.ANIMATION_DURATION, easing: 'cubic-bezier(0.22, 0.8, 0.2, 1)', fill: 'forwards' }
        );
        void anim.finished.then(finish).catch(finish);
      } else {
        // Fallback: CSS transition уже привязан к exitDelta/getExitTransform().
        setTimeout(finish, reduceMotion ? 0 : this.ANIMATION_DURATION);
      }
    });
  }

  // === STYLES ===

  getExitTransform(): string {
    const delta = this.exitDelta();
    const rotate = delta * 0.05;
    return `translateX(${delta}px) rotate(${rotate}deg)`;
  }

  getCurrentTransform(): string {
    if (this.exitingProfile()) return '';
    if (!this.isDragging()) return '';
    const delta = this.dragDelta();
    const rotate = delta * 0.05;
    return `translateX(${delta}px) rotate(${rotate}deg)`;
  }

  /** Прогресс свайпа 0..1: управляет "всплытием" следующей карточки. */
  getNextCardProgress(): number {
    if (this.exitingProfile()) return 1;
    if (!this.isDragging()) return 0;
    return Math.min(Math.abs(this.dragDelta()) / this.getSwipeThreshold(), 1);
  }

  getNextCardTransform(): string {
    const p = this.getNextCardProgress();
    const scale = 0.94 + 0.06 * p;
    const translateY = 12 * (1 - p);
    return `scale(${scale}) translateY(${translateY}px)`;
  }

  getNextCardOpacity(): number {
    return 0.6 + 0.4 * this.getNextCardProgress();
  }

  getNextCardFilter(): string {
    const p = this.getNextCardProgress();
    const blur = 1.5 * (1 - p);
    const brightness = 0.82 + 0.18 * p;
    return `blur(${blur}px) brightness(${brightness})`;
  }

  getOverlayOpacity(): number {
    const delta = Math.abs(this.isDragging() ? this.dragDelta() : this.exitDelta());
    return Math.min(delta / this.getSwipeThreshold(), 1) * 0.9;
  }

  // === ACTIONS ===

  onLikeClick(): void {
    const profile = this.profiles()[0];
    if (!profile) return;

    this.performSwipe('right', !this.cameFromSearch());
    this.registerLike(profile);
  }

  /** Отправляем лайк и ловим момент, когда он стал взаимным. */
  private registerLike(profile: Profile): void {
    if (this.isSelfPreview()) return;
    if (!this.authService.getCachedUserId()) return;

    // Любой лайк может создать новую пару — кэш «Взаимных» больше не актуален.
    this.pageStateService.clearMatchState();

    this.profileService.likeProfile(profile.id).subscribe({
      next: (response) => {
        if (response?.isMutual === true) {
          this.matchProfileId.set(profile.id);
          this.matchProfileName.set(profile.name);
        }
      },
      error: (err) => {
        console.error('Не удалось сохранить лайк:', err);
      }
    });
  }

  onStartMatchChat(): void {
    const id = this.matchProfileId();
    if (!id) return;

    this.matchProfileId.set(null);
    this.matchProfileName.set(null);
    this.onChatClick(id);
  }

  /** Взаимный лайк → сначала «Идеи для встречи», затем чат. */
  onStartMeetingRoute(): void {
    const id = this.matchProfileId();
    if (!id) return;

    this.meetingRoutePartnerId.set(id);
    this.meetingRoutePartnerName.set(this.matchProfileName());
    this.matchProfileId.set(null);
    this.matchProfileName.set(null);
  }

  onMeetingRouteClose(): void {
    this.meetingRoutePartnerId.set(null);
    this.meetingRoutePartnerName.set(null);
  }

  onMeetingRouteChat(): void {
    const id = this.meetingRoutePartnerId();
    this.onMeetingRouteClose();
    if (id) this.onChatClick(id);
  }

  onDismissMatch(): void {
    this.matchProfileId.set(null);
    this.matchProfileName.set(null);
  }

  onDislikeClick(): void {
    //console.log('onDislikeClick()');
    this.performSwipe('left', !this.cameFromSearch());
  }

  onChatClick(id: string): void {
    if (this.isSelfPreview()) return;
    console.log("[onChatClick] Запускаем для profile id:", id);
    console.log("[onChatClick] userid:", this.authService.getCachedUserId());
    if (!this.authService.getCachedUserId()) {
      console.warn("Профиль не загружен");
      this.toast.warning('Для начала диалога нужно <br><a href="/auth">зарегистрироваться</a>');
      return;
    }

    this.http.post<any>(`${this.base}/chats/get-or-create/${id}`, null, { withCredentials: true })
      .subscribe({
        next: (response) => {
          //console.log("[get-or-create] Полный ответ:", response);
          //console.log("[get-or-create] userId →", response.userId);
          //console.log("[get-or-create] chatId →", response.chatId);

          if (!response.userId) {
            console.warn("!!! Сервер НЕ вернул userId !!!");
          }

          const chatId = response.chatId ?? response.id;
          const chat: Chat = {
            id: chatId,
            name: response.name ?? 'Неизвестный',
            userId: response.userId,
            lastMessageTime: response.lastMessageTime ?? undefined,
            time: response.time,
            unreadMessagesCount: response.unreadMessagesCount ?? 0,
            status: true
          };

          // Чат уже создан на сервере — сразу показываем его в списке,
          // не дожидаясь первого сообщения.
          this.chatService.upsertChat(chat);

          this.chatService.activeUserId.set(response.userId);
          this.chatService.activeChatId.set(chatId);

          // ← можно добавить проверку
          setTimeout(() => {
            console.log("[после set] activeUserId теперь:", this.chatService.activeUserId());
          }, 0);

          this.router.navigateByUrl(`/chat/${chatId}`);
        },
        error: (err) => {
          if (err.status === 401) {           // ✅ сервер сам скажет, что нет авторизации
            this.router.navigateByUrl('/auth');
            return;
          }
          if (err.error?.code === 'MUTUAL_LIKE_REQUIRED') {
            this.toast.warning('💕 Нужен взаимный лайк, чтобы начать переписку');
          } else if (err.error?.code === 'USER_BLOCKED') {
            this.toast.warning('Переписка с этим пользователем недоступна');
          } else {
            console.error('Ошибка:', err);
          }
        }
      });
  }

  private applyProfileFix(
    profile: Profile,
    request$: Observable<any>,
    optimistic?: (p: Profile) => Partial<Profile>
  ): void {
    if (this.isAnimating() || this.isFixingProfile()) return;

    this.isFixingProfile.set(true);
    request$.subscribe({
      next: () => {
        if (optimistic) {
          const patch = optimistic(profile);
          this.profiles.update(list =>
            list.map((p, i) => i === 0 && p.id === profile.id ? { ...p, ...patch } : p)
          );
        }

        this.http
          .get<any>(`${this.base}/Users/view?id=${profile.id}`, { withCredentials: true })
          .subscribe({
            next: (user) => {
              const newName = user?.caption ?? user?.Caption ?? profile.name;
              const newSex = user?.sex ?? user?.Sex ?? (optimistic ? (optimistic(profile).sex ?? profile.sex ?? null) : (profile.sex ?? null));
              this.profiles.update(list =>
                list.map((p, i) =>
                  i === 0 && p.id === profile.id ? { ...p, name: newName, sex: newSex } : p
                )
              );
              this.isFixingProfile.set(false);
            },
            error: () => {
              if (!optimistic) {
                this.toast.error('Не удалось обновить карточку');
              }
              this.isFixingProfile.set(false);
            }
          });
      },
      error: () => {
        this.toast.error('Не удалось применить изменение');
        this.isFixingProfile.set(false);
      }
    });
  }

  /** Временный фикс: переключить пол анкеты. */
  onChangeSex(profile: Profile): void {
    this.applyProfileFix(
      profile,
      this.profileService.changeSex(profile.id),
      (p) => (p.sex === null || p.sex === undefined ? {} : { sex: !p.sex })
    );
  }

  /** Временный фикс: подобрать новое имя для текущего пола анкеты. */
  onChangeName(profile: Profile): void {
    this.applyProfileFix(profile, this.profileService.changeName(profile.id));
  }

  nextPhoto(): void {
    if (this.isAnimating()) return;
    const photos = this.profiles()[0]?.photoUrls;
    if (!photos || photos.length <= 1) return;
    this.currentPhotoIndex.update(i => i >= photos.length - 1 ? 0 : i + 1);
    this.imageLoaded.set(false);
    this.overlayTheme.set(null);
  }

  prevPhoto(): void {
    if (this.isAnimating()) return;
    const photos = this.profiles()[0]?.photoUrls;
    if (!photos || photos.length <= 1) return;
    this.currentPhotoIndex.update(i => i <= 0 ? photos.length - 1 : i - 1);
    this.imageLoaded.set(false);
    this.overlayTheme.set(null);
  }

  onImageLoad(event?: Event): void {
    this.imageLoaded.set(true);
    
    const img = event?.target as HTMLImageElement | null;
    if (img) {
      this.overlayTheme.set(pickIconTheme(img));
    } else {
      this.overlayTheme.set(null);
    }
  }

  get overlayThemeClass(): string {
    const theme = this.overlayTheme();
    return theme ? photoIconClass(theme) : '';
  }
}
