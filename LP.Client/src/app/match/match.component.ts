import { Component, ElementRef, Inject, OnInit, viewChild, OnDestroy, HostListener, AfterViewInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatMenuModule } from '@angular/material/menu';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { HttpClient } from '@angular/common/http';
import { API_BASE_URL, DEFAULT_AVATAR_URL } from './../app.config';
import { Router, RouterLink } from '@angular/router';
import { ImageData } from './../Interfaces/ImageData';
import { formatDistance, getPeopleWord } from './../common/usefull.utils';
import { PageStateService } from './../services/PageStateService';
import { PageState } from './../Interfaces/PageState';
import { generateGUID } from '../common/GUID';
import { SplashScreenComponent } from '../splash/splash.component';
import { PhotoIconTheme, photoIconClass, pickIconTheme } from '../common/photo-icon-theme';
import { Chat, ChatService } from '../services/ChatService';
import { ToastService } from '../common/toast.service';
import { ConfirmDialogService } from '../common/confirm-dialog.service';
import { MeetingRouteComponent } from '../meeting-route/meeting-route.component';

import { AppIconComponent } from '../common/app-icon.component';
type TabType = 'mutual' | 'viewed' | 'likesMe' | 'iLike';

interface PaginationState {
  currentPage: number;
  hasMore: boolean;
  isLoading: boolean;
}

@Component({
  selector: 'match-component',
  standalone: true,
  imports: [CommonModule, RouterLink, MatButtonModule, MatMenuModule, MatProgressSpinnerModule, SplashScreenComponent,
    AppIconComponent, MeetingRouteComponent
  ],
  templateUrl: './match.component.html',
  styleUrl: './match.component.scss'
})
export class MatchComponent implements OnInit, AfterViewInit, OnDestroy {
  galleryContainerRef = viewChild.required<ElementRef>('galleryContainer');
  baseUrl: string;
  defaultAvatarUrl: string;
  activeTab: TabType = 'likesMe';
  private currentScrollPosition: number = 0;

  protected readonly formatDistance = formatDistance;
  protected readonly getPeopleWord = getPeopleWord;

  allImages: ImageData[] = [];
  isLoading = true;
  isLoadingMore = false;
  /** Splash показываем только при первом открытии страницы, не при смене вкладок. */
  showSplash = true;

  tabCounts: Partial<Record<TabType, number>> = {};

  /** Взаимный лайк из «Я нравлюсь»: показываем тот же splash, что и в /vote. */
  matchProfileId: string | null = null;
  matchProfileName: string | null = null;
  routePartnerId: string | null = null;
  routePartnerName: string | null = null;
  /** Защита от повторного нажатия, пока запрос в полёте. */
  likingUserId: string | null = null;

  get matchProfileHref(): string | null {
    return this.matchProfileId ? `/vote/${this.matchProfileId}` : null;
  }

  currentPage: number = 1;
  pageSize: number = 20; // Количество элементов на странице
  sortGUID: string = '';
  hasMore: boolean = true; // Есть ли еще данные для загрузки

  private scrollDebounceTimer: any;
  private scrollListener?: () => void;

  // Пагинация для каждой вкладки отдельно
  private paginationMap: Map<TabType, PaginationState> = new Map([
    ['mutual', { currentPage: 1, hasMore: true, isLoading: false }],
    ['viewed', { currentPage: 1, hasMore: true, isLoading: false }],
    ['likesMe', { currentPage: 1, hasMore: true, isLoading: false }],
    ['iLike', { currentPage: 1, hasMore: true, isLoading: false }]    
  ]);

  private isRestoringState = false;
  private shouldRestoreScroll = false;
  private savedScrollPosition: number = 0;

  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private base: string,
    @Inject(DEFAULT_AVATAR_URL) private avatarUrl: string,
    private pageStateService: PageStateService,
    private chatService: ChatService,
    private toast: ToastService,
    private router: Router,
    private confirmDialog: ConfirmDialogService
  ) {
    this.baseUrl = base;
    this.defaultAvatarUrl = avatarUrl;
  }

  ngOnInit() {
    scroll(0, 0);
    const savedState = this.pageStateService.getState('match');
    const savedCategory = savedState?.category as TabType | undefined;
    const canRestore = !!savedState
      && !!savedCategory
      && savedCategory !== 'mutual' // mutual must refresh to show new pairs
      && ['mutual', 'viewed', 'likesMe', 'iLike'].includes(savedCategory);

    if (canRestore) {
      this.activeTab = savedCategory!;
      this.restoreState(savedState);
    } else {
      this.sortGUID = generateGUID();
      this.isLoading = true;
      // При входе на страницу всегда обновляем «Взаимные»: новая пара,
      // появившаяся после лайка, не должна остаться в устаревшем кэше.
      this.activeTab = 'mutual';
      this.allImages = [];
      this.pageStateService.clearMatchState();
      this.loadImages(true);
    }
  }

  ngAfterViewInit(): void {
    if (this.shouldRestoreScroll) {
      this.restoreScrollPosition();
    }
    this.attachScrollListener();
  }

  ngOnDestroy() {
    this.saveStateBeforeLeave();
    // Убираем слушатель при уничтожении компонента
    if (this.scrollListener) {
      const container = this.galleryContainerRef()?.nativeElement;
      if (container) {
        container.removeEventListener('scroll', this.scrollListener);
      }
    }
    clearTimeout(this.scrollDebounceTimer);
  }

  /** Цвет иконки удаления подбирается по яркости фото, как и в user-photo. */
  private readonly deleteIconTheme = new Map<string, PhotoIconTheme>();

  photoKey(image: ImageData): string {
    return image.photoId || image.userId;
  }

  deleteIconClass(image: ImageData): string {
    return photoIconClass(this.deleteIconTheme.get(this.photoKey(image)) ?? 'dark');
  }

  onPhotoLoad(event: Event, key: string): void {
    this.deleteIconTheme.set(key, pickIconTheme(event.target as HTMLImageElement));
  }

  getImageUrl(photoId: string | null | undefined): string {
    if (!photoId || photoId === '00000000-0000-0000-0000-000000000000') {
      return 'assets/default-avatar.svg';//this.defaultAvatarUrl;
    }
    return `${this.baseUrl}/Photos/image/${photoId}`;
  }

  private restoreState(state: PageState): void {
    if (!state || !state.images || !Array.isArray(state.images)) {
      console.warn('Invalid state received, loading fresh data');
      this.loadImages(true);
      return;
    }
    this.isRestoringState = true;

    // Восстанавливаем пагинацию
    this.currentPage = state.pagination.currentPage;
    this.hasMore = state.pagination.hasMore;
    this.savedScrollPosition = state.scrollPosition;
    this.activeTab = state.category as TabType;

    // Восстанавливаем изображения
    this.allImages = [...state.images];
    this.tabCounts = state.tabCounts ?? {};
    this.isLoading = false;
    this.showSplash = false;
    
    // Отмечаем, что нужно восстановить скролл    
    this.shouldRestoreScroll = true;
    this.isRestoringState = false;
    this.sortGUID = state.sortGUID;

    // Обновляем счётчики (список восстановлен из кэша, counts могли устареть).
    this.http.get<any>(this.baseUrl + '/Votes/match', {
      withCredentials: true,
      params: { category: this.activeTab, page: '1', pageSize: '1' }
    }).subscribe({
      next: (response) => {
        const counts = response?.counts;
        if (counts) this.tabCounts = counts;
      },
      error: () => { /* counts are optional */ }
    });
  }

  private restoreScrollPosition(): void {
    if (!this.shouldRestoreScroll) return;

    // 🔥 Пробуем получить контейнер разными способами
    let container = this.galleryContainerRef()?.nativeElement;

    if (!container) {
      container = document.querySelector('.gallery-match-container') as HTMLElement;
    }

    if (container) {
      container.scrollTop = this.savedScrollPosition;

      // 🔥 Проверяем, действительно ли установилось
      setTimeout(() => {
        console.log('Actual scrollTop after restore:', container.scrollTop);
      }, 50);

      this.shouldRestoreScroll = false;
    } else {
      console.log('Cannot restore scroll: container=', !!container, 'position=', this.savedScrollPosition);
    }
  }

  // 🔥 Метод сохранения состояния
  private saveStateBeforeLeave(): void {
    const container = this.galleryContainerRef()?.nativeElement;
    const scrollPosition = container?.scrollTop || 0;

    this.pageStateService.saveState('match', {
      images: this.allImages,
      filters: {
        ageMin: 0,
        ageMax: 0,
        selectedCityId: '',
        useGeolocation: false,
        radiusKm: 0,
        cityControlValue: ''
      },
      pagination: {
        currentPage: this.currentPage,
        hasMore: this.hasMore
      },
      sortGUID: this.sortGUID,
      scrollPosition: this.currentScrollPosition,
      showFilters: false,
      timestamp: Date.now(),
      category: this.activeTab,
      tabCounts: this.tabCounts
    });
  }

  // Метод для подписки на скролл после загрузки данных
  private attachScrollListener(): void {
    setTimeout(() => {
      const galleryContainer = this.galleryContainerRef()?.nativeElement;
      if (galleryContainer) {
        galleryContainer.addEventListener('scroll', this.onGalleryScroll.bind(this));
      } else {
        console.log('Gallery container not found');
      }
    }, 0);
  }

  loadImages(isInitialLoad: boolean = false): void {
    if (isInitialLoad) {
      this.isLoading = true;
      this.currentPage = 1;
      this.hasMore = true;
    } else {
      if (this.isLoadingMore || !this.hasMore) return;
      this.isLoadingMore = true;
    }

    this.http.get<any>(this.baseUrl + '/Votes/match', {
      withCredentials: true,
      params: {
        category: this.activeTab,
        page: this.currentPage,
        pageSize: '20'
      } })
      .subscribe({
        next: (response) => {
          const data = Array.isArray(response) ? response : (response?.items ?? []);
          const counts = Array.isArray(response) ? null : response?.counts;
          if (counts) {
            this.tabCounts = counts;
          }

          if (isInitialLoad) {
            this.allImages = data;
            this.isLoading = false;
            this.showSplash = false;
            this.attachScrollListener();
          } else {
            if (data.length > 0) {
              this.allImages = [...this.allImages, ...data];
            }

            // Если пришло меньше данных, чем запрошено, значит это последняя страница
            if (data.length < this.pageSize) {
              this.hasMore = false;
            }

            this.isLoadingMore = false;
          }

          // Проверяем, если это первая загрузка и данных мало
          if (isInitialLoad && data.length === this.pageSize) {
            this.hasMore = true;
          }
        },
        error: (err) => {
          //console.error('Failed to load images:', err);
          if (isInitialLoad) {
            this.isLoading = false;
            this.showSplash = false;
          } else {
            this.isLoadingMore = false;
          }
        }
      });
  }

  loadMoreImages(): void {
    if (!this.isLoadingMore && this.hasMore) {
      this.currentPage++;
      this.loadImages();
    }
  }

  async onDelete(userId: string): Promise<void> {
    if (this.activeTab === 'mutual') {
      const confirmed = await this.confirmDialog.confirm({
        title: 'Убрать из взаимных?',
        message: 'Пользователь исчезнет из взаимных. Это действие уберёт ваш лайк.',
        confirmText: 'Убрать',
        cancelText: 'Отмена',
        tone: 'danger',
        icon: 'trash'
      });
      if (!confirmed) return;
    }

    const index = this.allImages.findIndex(img => img.userId === userId);
    const removed = index !== -1 ? this.allImages.splice(index, 1)[0] : null;
    if (removed) {
      const current = this.tabCounts[this.activeTab];
      if (typeof current === 'number' && current > 0) {
        this.tabCounts = { ...this.tabCounts, [this.activeTab]: current - 1 };
      }
    }

    this.http.post(`${this.baseUrl}/Votes/dislike/${userId}`, {}, {
      withCredentials: true
    }).subscribe({
      next: () => {
        this.pageStateService.clearMatchState();
      },
      error: (err) => {
        console.error('Failed to dislike user:', err);
        if (removed && index !== -1) {
          this.allImages.splice(index, 0, removed);
          const current = this.tabCounts[this.activeTab];
          if (typeof current === 'number') {
            this.tabCounts = { ...this.tabCounts, [this.activeTab]: current + 1 };
          }
        }
        this.toast.error('Не удалось выполнить действие');
      }
    });
  }

  /** Лайк в ответ: во вкладке «Я нравлюсь» этот человек уже лайкнул вас. */
  onLike(image: ImageData, event: Event): void {
    event.stopPropagation();
    if (this.likingUserId) return;

    this.likingUserId = image.userId;
    // Пара появилась сразу — кэш вкладок «Взаимные»/«Я нравлюсь» устарел.
    this.pageStateService.clearMatchState();

    this.http.post<{ isMutual?: boolean }>(`${this.baseUrl}/Votes/like/${image.userId}`, {}, {
      withCredentials: true
    }).subscribe({
      next: response => {
        this.likingUserId = null;
        // После лайка анкета уходит из «Я нравлюсь» в «Взаимные».
        this.allImages = this.allImages.filter(item => item.userId !== image.userId);

        const likesMe = this.tabCounts['likesMe'];
        const mutual = this.tabCounts['mutual'];
        this.tabCounts = {
          ...this.tabCounts,
          likesMe: typeof likesMe === 'number' && likesMe > 0 ? likesMe - 1 : likesMe,
          ...(response?.isMutual === true ? { mutual: (typeof mutual === 'number' ? mutual : 0) + 1 } : {})
        };

        if (response?.isMutual === true) {
          this.matchProfileId = image.userId;
          this.matchProfileName = image.name;
        } else {
          this.toast.success('Лайк отправлен');
        }
      },
      error: err => {
        this.likingUserId = null;
        console.error('Не удалось отправить лайк', err);
        this.toast.error('Не удалось отправить лайк');
      }
    });
  }

  onStartMatchChat(): void {
    const id = this.matchProfileId;
    if (!id) return;

    this.onDismissMatch();
    this.onChatClick(id);
  }

  /** Взаимный лайк → сначала «Идеи для встречи», затем чат. */
  onStartMeetingRoute(): void {
    const id = this.matchProfileId;
    if (!id) return;

    this.routePartnerId = id;
    this.routePartnerName = this.matchProfileName;
    this.onDismissMatch();
  }

  onMeetingRouteClose(): void {
    this.routePartnerId = null;
    this.routePartnerName = null;
  }

  onMeetingRouteChat(): void {
    const id = this.routePartnerId;
    this.onMeetingRouteClose();
    if (id) this.onChatClick(id);
  }

  onDismissMatch(): void {
    this.matchProfileId = null;
    this.matchProfileName = null;
  }

  openChat(userId: string, event: Event): void {
    event.stopPropagation();
    this.onChatClick(userId);
  }

  /** Тот же путь в чат, что и из mutual-splash в /vote. */
  private onChatClick(id: string): void {
    this.http.post<any>(`${this.baseUrl}/chats/get-or-create/${id}`, null, { withCredentials: true })
      .subscribe({
        next: response => {
          const chatId = response.chatId ?? response.id;
          if (!chatId) return;

          const chat: Chat = {
            id: chatId,
            name: response.name ?? 'Неизвестный',
            userId: response.userId,
            lastMessageTime: response.lastMessageTime ?? undefined,
            time: response.time,
            unreadMessagesCount: response.unreadMessagesCount ?? 0,
            status: true
          };

          // Чат виден в списке сразу, даже без первого сообщения.
          this.chatService.upsertChat(chat);
          this.chatService.activeUserId.set(response.userId);
          this.chatService.activeChatId.set(chatId);
          this.router.navigateByUrl(`/chat/${chatId}`);
        },
        error: err => {
          if (err.status === 401) {
            this.router.navigateByUrl('/auth');
          } else if (err.error?.code === 'MUTUAL_LIKE_REQUIRED') {
            this.toast.warning('Нужен взаимный лайк, чтобы начать переписку');
          } else if (err.error?.code === 'USER_BLOCKED') {
            this.toast.warning('Переписка с этим пользователем недоступна');
          } else {
            console.error('Не удалось открыть чат', err);
          }
        }
      });
  }

  @HostListener('window:scroll')
  onWindowScroll(): void {    
    // Используем дебаунс для оптимизации
    clearTimeout(this.scrollDebounceTimer);
    this.scrollDebounceTimer = setTimeout(() => {
      this.checkScrollPosition();
    }, 100);
  }

  onGalleryScroll(): void {
    const container = this.galleryContainerRef()?.nativeElement;
    if (container) {
      this.currentScrollPosition = container.scrollTop;
    }

    if (this.isLoadingMore || !this.hasMore) return;

    clearTimeout(this.scrollDebounceTimer);
    this.scrollDebounceTimer = setTimeout(() => {
      this.checkScrollPosition();
    }, 100);
  }

  checkScrollPosition(): void {
    // Получаем контейнер галереи
    const galleryContainer = document.querySelector('.gallery-match-container') as HTMLElement;
    if (!galleryContainer) return;

    const scrollTop = galleryContainer.scrollTop;
    const scrollHeight = galleryContainer.scrollHeight;
    const clientHeight = galleryContainer.clientHeight;

    // Порог срабатывания - 100px от конца
    const threshold = 100;

    if (scrollHeight - (scrollTop + clientHeight) < threshold) {
      this.loadMoreImages();
    }
  }  

  setActiveTab(tab: TabType): void {
    if (this.activeTab === tab) return;    

    this.activeTab = tab;

    const savedState = this.pageStateService.getState('match');
    if (savedState && savedState.category === tab) {
      this.restoreState(savedState);
    } else {
      this.allImages = [];
      this.loadImages(true);
    }    
  }

  filteredImages(): ImageData[] {
    if (!Array.isArray(this.allImages)) {
      return [];
    }
    return this.allImages.filter(img => img.category === this.activeTab);
  }

  
}
