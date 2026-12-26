import { Component, Inject, OnInit, HostListener, ElementRef, AfterViewInit, OnDestroy, ViewChild, ChangeDetectorRef, viewChild, ViewEncapsulation } from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatMenuModule } from '@angular/material/menu';
import { MatButtonModule } from '@angular/material/button';
import { MatSliderModule } from '@angular/material/slider';
import { MatSelectModule } from '@angular/material/select';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatInputModule } from '@angular/material/input';
import { FormControl, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { API_BASE_URL, DEFAULT_AVATAR_URL } from './../app.config';
import { RouterLink } from '@angular/router';
import { LocationService, LocationCoords } from './../services/LocationService';
import { PageStateService } from '../services/PageStateService';
import { NavigationService } from './../services/NavigationService';
import { formatDistance, getPeopleWord } from './../common/usefull.utils';
import { City, NearestCityResponse } from './../Interfaces/CityLocation';

import { ImageData } from './../Interfaces/ImageData';
import { PageState } from '../Interfaces/PageState';

import { catchError, generate, map, Observable, of, startWith } from 'rxjs';
import { MatAutocompleteSelectedEvent } from '@angular/material/autocomplete';
import { generateGUID } from '../common/GUID';
import { SplashScreenComponent } from '../splash/splash.component';

import { AppIconComponent } from '../common/app-icon.component';
interface Interest {
  id: string;
  name: string;
}

interface SearchFilters {
  ageMin: number;
  ageMax: number;
  cityId: string | null;
  useGeolocation: boolean;
  latitude?: number;
  longitude?: number;
  radiusKm: number;
  onlySharedInterests: boolean;
  page?: number;
  pageSize?: number;
  sortGUID?: string;
}

@Component({
  selector: 'search-component',
  standalone: true,
  encapsulation: ViewEncapsulation.None,
  imports: [
    CommonModule,
    RouterLink,
    MatButtonModule,
    MatMenuModule,
    MatTooltipModule,
    MatSliderModule,
    MatSelectModule,
    MatFormFieldModule,
    MatProgressSpinnerModule,
    MatSlideToggleModule,
    MatAutocompleteModule,
    MatInputModule,
    FormsModule,
    ReactiveFormsModule,
    SplashScreenComponent
  ,
    AppIconComponent
  ],
  templateUrl: './search.component.html',
  styleUrl: './search.component.scss'
})
export class SearchComponent implements OnInit, AfterViewInit, OnDestroy {
  galleryContainerRef = viewChild<ElementRef>('galleryContainer');

  protected readonly formatDistance = formatDistance;
  protected readonly getPeopleWord = getPeopleWord;

  allImages: ImageData[] = []; // Все загруженные изображения
  isLoading = true;
  isLoadingMore = false; // Флаг загрузки дополнительных данных
  baseUrl: string;
  defaultAvatarUrl: string;

  // 🔥 ФИЛЬТРЫ
  ageMin: number = 18;
  ageMax: number = 80;
  onlySharedInterests: boolean = false;
  selectedInterests: string[] = [];
  availableInterests: Interest[] = [];

  // 🌍 ГОРОД И ГЕОЛОКАЦИЯ
  cityControl = new FormControl<City | string>('');
  availableCities: City[] = [];
  filteredCities: Observable<City[]> = of([]);
  selectedCityId: string = '';
  useGeolocation: boolean = false;
  radiusKm: number = 50;

  // Состояние геолокации
  isLocating = false;
  locationError: string | null = null;
  currentPosition: LocationCoords | null = null;
  private currentScrollPosition: number = 0;

  showFilters: boolean = true;

  // Пагинация
  currentPage: number = 1;
  pageSize: number = 20; // Количество элементов на странице

  
  sortGUID: string = generateGUID();
  hasMore: boolean = true; // Есть ли еще данные для загрузки

  // Дебаунс для скролла
  private scrollDebounceTimer: any;
  private scrollListener?: () => void;

  private shouldRestoreScroll = false;
  private savedScrollPosition: number = 0;

  showGeoHint: boolean = false;
  private readonly GEO_HINT_KEY = 'geo_hint_shown';
  private readonly AGE_FILTERS_KEY = 'search_age_filters';
  

  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private base: string,
    @Inject(DEFAULT_AVATAR_URL) private avatarUrl: string,
    private locationService: LocationService,
    private pageStateService: PageStateService,
    private navigationService: NavigationService,
    private cdr: ChangeDetectorRef
  ) {
    this.baseUrl = base;
    this.defaultAvatarUrl = avatarUrl;
  }

  ngOnInit(): void {
    scroll(0, 0);
    // Возрастные фильтры переживают перезагрузку страницы (в отличие от in-memory состояния).
    this.restoreFilters();
    const savedState = this.pageStateService.getState('search');

    if (savedState) {
      try {
        this.restoreState(savedState);
      } catch (e) {
        console.error('Failed to restore search state, resetting:', e);
        this.pageStateService.clearState('search');
        this.shouldRestoreScroll = false;
        this.sortGUID = generateGUID();
        this.isLoading = true;
        this.loadCities();
        this.setupCityAutocomplete();
      }
    } else {
      // Обычная инициализация
      this.sortGUID = generateGUID();
      this.isLoading = true; // 🔥 Явно устанавливаем
      this.loadCities();
      this.setupCityAutocomplete();
    }

    this.checkGeoHint();
  }

  private onWindowScrollBound = this.onWindowScroll.bind(this);

  ngAfterViewInit(): void {    
    if (this.shouldRestoreScroll) {
      this.restoreScrollPosition();
    }
    this.attachScrollListener();
    window.addEventListener('scroll', this.onWindowScrollBound);
  }

  ngOnDestroy(): void {
    this.saveStateBeforeLeave();
    // Убираем слушатель при уничтожении компонента
    if (this.scrollListener) {
      const container = this.galleryContainerRef()?.nativeElement;    
      if (container) {
        container.removeEventListener('scroll', this.scrollListener);
      }
    }
    clearTimeout(this.scrollDebounceTimer);
    window.removeEventListener('scroll', this.onWindowScrollBound);
  }

  getAvatarUrl(userId: string | null | undefined): string | null {
    if (!userId) return null;
    return `${this.baseUrl}/Photos/avatar/${userId}`;
  }

  getPhotoUrl(photoId: string | null | undefined): string | null {
    if (!photoId || photoId === '00000000-0000-0000-0000-000000000000') {
      return null;
    }
    return `${this.baseUrl}/Photos/image/${photoId}`;
  }

  getImageUrl(photoId: string | null | undefined): string {
    return this.getPhotoUrl(photoId) ?? this.defaultAvatarUrl ?? 'assets/default-avatar.svg';
  }

  onImageError(image: ImageData, event: Event): void {
    const img = event.target as HTMLImageElement | null;
    if (!img) return;

    const fallback = image.fallbackImageUrl;
    if (fallback && img.src !== fallback) {
      image.imageUrl = fallback;
      image.fallbackImageUrl = null;
      img.src = fallback;
      return;
    }

    const def = this.defaultAvatarUrl ?? 'assets/default-avatar.svg';
    if (img.src !== def) {
      image.imageUrl = def;
      image.fallbackImageUrl = null;
      img.src = def;
    }
  }


  // Добавьте новые методы:
  private checkGeoHint(): void {
    const hintShown = localStorage.getItem(this.GEO_HINT_KEY);
    if (!hintShown) {
      // Показываем подсказку с небольшой задержкой для анимации
      setTimeout(() => {
        this.showGeoHint = true;
      }, 500);
    }
  }

  hideGeoHint(): void {
    this.showGeoHint = false;
    localStorage.setItem(this.GEO_HINT_KEY, 'true');
  }

  /** Сохраняет фильтры, чтобы они не сбрасывались при F5. */
  private persistFilters(): void {
    try {
      sessionStorage.setItem(
        this.AGE_FILTERS_KEY,
        JSON.stringify({
          ageMin: this.ageMin,
          ageMax: this.ageMax,
          onlySharedInterests: this.onlySharedInterests
        })
      );
    } catch {
      // sessionStorage может быть недоступен (приватный режим) — молча игнорируем.
    }
  }

  private restoreFilters(): void {
    try {
      const raw = sessionStorage.getItem(this.AGE_FILTERS_KEY);
      if (!raw) return;

      const parsed = JSON.parse(raw) as { ageMin?: number; ageMax?: number; onlySharedInterests?: boolean };
      const min = Number(parsed?.ageMin);
      const max = Number(parsed?.ageMax);

      if (Number.isFinite(min) && min >= 18 && min <= 80) {
        this.ageMin = min;
      }
      if (Number.isFinite(max) && max >= 18 && max <= 80) {
        this.ageMax = max;
      }
      if (this.ageMin > this.ageMax) {
        this.ageMin = 18;
        this.ageMax = 80;
      }
      if (typeof parsed?.onlySharedInterests === 'boolean') {
        this.onlySharedInterests = parsed.onlySharedInterests;
      }
    } catch {
      sessionStorage.removeItem(this.AGE_FILTERS_KEY);
    }
  }

  private restoreState(state: PageState): void {
    const filters = state.filters;
    const pagination = state.pagination;
    const images = Array.isArray(state.images) ? state.images : [];

    // Восстанавливаем фильтры
    const restoredAgeMin = Number(filters?.ageMin);
    const restoredAgeMax = Number(filters?.ageMax);
    this.ageMin = Number.isFinite(restoredAgeMin) && restoredAgeMin >= 18 && restoredAgeMin <= 80 ? restoredAgeMin : 18;
    this.ageMax = Number.isFinite(restoredAgeMax) && restoredAgeMax >= 18 && restoredAgeMax <= 80 ? restoredAgeMax : 80;
    if (this.ageMin > this.ageMax) {
      this.ageMin = 18;
      this.ageMax = 80;
    }
    this.selectedCityId = filters?.selectedCityId ?? '';

    // Координаты нужны, чтобы запрос поиска с useGeolocation работал после восстановления.
    // Если их нет (старое сохранённое состояние), сбрасываем геолокацию — иначе cityId игнорируется.
    const restoredLatitude = Number(filters?.latitude);
    const restoredLongitude = Number(filters?.longitude);
    const hasPosition = Number.isFinite(restoredLatitude) && Number.isFinite(restoredLongitude);
    this.useGeolocation = Boolean(filters?.useGeolocation) && hasPosition;
    this.currentPosition = hasPosition
      ? { latitude: restoredLatitude, longitude: restoredLongitude, accuracy: 0, timestamp: Date.now() }
      : null;
    this.locationError = null;
    this.isLocating = false;

    const restoredRadius = Number(filters?.radiusKm);
    this.radiusKm = Number.isFinite(restoredRadius) && restoredRadius >= 1 && restoredRadius <= 500
      ? restoredRadius
      : 50;
    this.onlySharedInterests = Boolean(filters?.onlySharedInterests);
    this.showFilters = state.showFilters ?? true;

    // Восстанавливаем пагинацию
    this.currentPage = pagination?.currentPage ?? 1;
    this.hasMore = pagination?.hasMore ?? true;
    this.savedScrollPosition = state.scrollPosition ?? 0;
    this.sortGUID = state.sortGUID || generateGUID();
    
    // Восстанавливаем изображения
    this.allImages = [...images];
    this.isLoading = false;

    this.cdr.detectChanges();
    // Отмечаем, что нужно восстановить скролл
    this.shouldRestoreScroll = true;

    // Города грузим асинхронно; после загрузки ставим сохранённый город,
    // а не город из профиля, чтобы не потерять выбранный фильтр.
    if (this.availableCities.length === 0) {
      this.loadCities(true, filters?.cityControlValue ?? null);
    } else {
      const cityControlValue = filters?.cityControlValue ?? null;
      const city = this.availableCities.find(c => c.id === this.selectedCityId)
        ?? this.availableCities.find(c => c.name === cityControlValue);
      if (city) {
        this.cityControl.setValue(city);
      } else if (cityControlValue) {
        this.cityControl.setValue(cityControlValue);
      }
    }
  }

  private restoreScrollPosition(): void {
    if (!this.shouldRestoreScroll) return;

    window.scrollTo(0, this.savedScrollPosition);

    // 🔥 Пробуем получить контейнер разными способами
    let container = this.galleryContainerRef()?.nativeElement;

    if (!container) {
      container = document.querySelector('.gallery-search-container') as HTMLElement;
    }

    if (container) {
      // 🔥 Проверяем, действительно ли установилось
      setTimeout(() => {
        container.scrollTop = this.savedScrollPosition;      
        console.log('Actual scrollTop after restore:', container.scrollTop);
      }, 100);

      this.shouldRestoreScroll = false;
    } else {
      console.log('Cannot restore scroll: container=', !!container, 'position=', this.savedScrollPosition);
    }
  }

  // 🔥 Метод сохранения состояния
  private saveStateBeforeLeave(): void {    
    //const container = this.galleryContainerRef()?.nativeElement;    
    //const scrollPosition = container?.scrollTop || 0;

    //console.log('saveStateBeforeLeave-', this.currentScrollPosition);

    const currentCityValue = this.cityControl.value;
    const cityName = typeof currentCityValue === 'string'
      ? currentCityValue
      : currentCityValue?.name || null;    

    this.pageStateService.saveState('search', {
      images: this.allImages,
      filters: {
        ageMin: this.ageMin,
        ageMax: this.ageMax,
        selectedCityId: this.selectedCityId,
        useGeolocation: this.useGeolocation,
        radiusKm: this.radiusKm,
        onlySharedInterests: this.onlySharedInterests,
        cityControlValue: cityName,
        latitude: this.currentPosition?.latitude ?? null,
        longitude: this.currentPosition?.longitude ?? null
      },
      pagination: {
        currentPage: this.currentPage,
        hasMore: this.hasMore
      },
      sortGUID: this.sortGUID,
      scrollPosition: this.currentScrollPosition,
      showFilters: this.showFilters,
      timestamp: Date.now(),
      category: 'search'
    });
  }
  
  // Метод для подписки на скролл после загрузки данных
  private attachScrollListener(): void {
    setTimeout(() => {
      // Предпочтительный вариант — самый внешний скроллируемый контейнер
      let scrollContainer = this.galleryContainerRef()?.nativeElement?.closest('.gallery-wrapper') as HTMLElement;

      // Если не нашли — fallback на сам gallery-search-container
      if (!scrollContainer?.scrollHeight) {
        scrollContainer = this.galleryContainerRef()?.nativeElement;
      }

      // Последний fallback — window
      if (!scrollContainer) {
        console.warn("Не найден скроллируемый контейнер → используем window");
        window.addEventListener('scroll', this.onWindowScroll.bind(this));
        return;
      }

      // Удаляем старый слушатель, если был
      if (this.scrollListener) {
        scrollContainer.removeEventListener('scroll', this.scrollListener);
      }

      this.scrollListener = this.onGalleryScroll.bind(this);
      scrollContainer.addEventListener('scroll', this.scrollListener);

      //console.log("Слушатель скролла успешно привязан к →", scrollContainer.className || scrollContainer.tagName);

    }, 50); // небольшой таймаут помогает при сложных layout'ах
  }

  setupCityAutocomplete(): void {
    this.filteredCities = this.cityControl.valueChanges.pipe(
      startWith(''),
      map(value => {
        const name = typeof value === 'string' ? value : value?.name;
        return name ? this._filterCities(name as string) : this.availableCities.slice();
      })
    );
  }

  private _filterCities(name: string): City[] {
    const filterValue = name.toLowerCase();
    return this.availableCities.filter(city =>
      city.name.toLowerCase().includes(filterValue)
    );
  }

  displayCityFn(city: City | string): string {
    return typeof city === 'string' ? city : city?.name || '';
  }

  onCitySelected(event: MatAutocompleteSelectedEvent): void {
    const city = event.option.value as City;
    this.selectedCityId = city.id;
    this.useGeolocation = false;
    this.currentPosition = null;
    this.locationError = null;
    this.resetPagination();
    this.onFilterChange();
  }

  loadCities(restoreCity: boolean = false, cityControlValue: string | null = null): void {
    this.http.get<City[]>(this.baseUrl + '/City/list', { withCredentials: true })
      .subscribe({
        next: (cities) => {
          this.availableCities = cities;
          if (restoreCity) {
            const city = this.availableCities.find(c => c.id === this.selectedCityId)
              ?? this.availableCities.find(c => c.name === cityControlValue);
            if (city) {
              this.cityControl.setValue(city);
            }
          } else {
            this.loadProfile();
          }
        },
        error: (err) => {
          console.error('Failed to load cities:', err);
          this.availableCities = [];
          this.isLoading = false;
        }
      });
  }

  loadProfile(): void {
    this.http.get<any>(this.baseUrl + '/Users/info', { withCredentials: true })
      .subscribe({
        next: (user) => {          
          if (user.townId) {
            const city = this.availableCities.find(c => c.id === user.townId);

            if (city) {
              // Устанавливаем найденный город
              this.cityControl.setValue(city);
              this.selectedCityId = city.id;              
              //this.loadImages(true);
            }
          }
          this.isLoading = false;
        },
        error: (err) => {
          console.error('Failed to load profile:', err);
          this.isLoading = false;
        }
      });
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

    const filters: SearchFilters = {
      ageMin: this.ageMin,
      ageMax: this.ageMax,
      cityId: this.selectedCityId || null,
      useGeolocation: this.useGeolocation,
      radiusKm: this.radiusKm,
      onlySharedInterests: this.onlySharedInterests,
      page: this.currentPage,
      pageSize: this.pageSize,
      sortGUID: this.sortGUID
    };

    if (this.useGeolocation && this.currentPosition) {
      filters.latitude = this.currentPosition.latitude;
      filters.longitude = this.currentPosition.longitude;
    }

    this.http.post<ImageData[]>(this.baseUrl + '/Votes/search', filters, { withCredentials: true })
      .subscribe({
        next: (data) => {
          // Аватар приоритетно, при ошибке загрузки — первое фото профиля (или main), затем дефолт
          const processedData: ImageData[] = data.map(img => {
            const fallback = this.getPhotoUrl(img.firstPhotoId ?? img.photoId);
            const avatar = this.getAvatarUrl(img.userId);
            return {
              ...img,
              imageUrl: avatar ?? fallback ?? this.defaultAvatarUrl ?? 'assets/default-avatar.svg',
              fallbackImageUrl: avatar ? fallback : null
            };
          });

          if (isInitialLoad) {
            this.allImages = processedData;
            this.isLoading = false;
            this.attachScrollListener();
          } else {
            if (processedData.length > 0) {
              this.allImages = [...this.allImages, ...processedData];
            }

            if (data.length < this.pageSize) {
              this.hasMore = false;
            }

            this.isLoadingMore = false;
          }

          if (isInitialLoad && data.length === this.pageSize) {
            this.hasMore = true;
          }
        },
        error: (err) => {
          console.error('Failed to load images:', err);
          if (isInitialLoad) {
            this.isLoading = false;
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

//  @HostListener('window:scroll')
  onWindowScroll(): void {    
    this.currentScrollPosition = window.scrollY || document.documentElement.scrollTop;
    //console.log('🔥 onWindowScroll сработал! ', this.currentScrollPosition);
    if (this.showFilters) return;
    // Используем дебаунс для оптимизации
    clearTimeout(this.scrollDebounceTimer);
    this.scrollDebounceTimer = setTimeout(() => {
      this.checkScrollPosition();
    }, 100);
  }

  onGalleryScroll(): void {
    console.log('🔥 onGalleryScroll сработал!', {
      showFilters: this.showFilters,
      isLoadingMore: this.isLoadingMore,
      hasMore: this.hasMore,
      scrollTop: this.galleryContainerRef()?.nativeElement?.closest('.gallery-wrapper')?.scrollTop || '—'
    });

    const container = this.galleryContainerRef()?.nativeElement;
    if (container) {
      this.currentScrollPosition = container.scrollTop;
      console.log('onGalleryScroll - ', this.currentScrollPosition);
    }

    if (this.showFilters || this.isLoadingMore || !this.hasMore) return;

    clearTimeout(this.scrollDebounceTimer);
    this.scrollDebounceTimer = setTimeout(() => {
      this.checkScrollPosition();
    }, 100);
  }

  checkScrollPosition(): void {
    // Получаем контейнер галереи
    const galleryContainer = document.querySelector('.gallery-search-container') as HTMLElement;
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

  onGeolocationClick(): void {
    this.hideGeoHint();

    this.isLocating = true;
    this.locationError = null;

    this.locationService.getCurrentPosition()
      .pipe(
        catchError(err => {
          this.locationError = err;
          this.isLocating = false;
          return of(null);
        })
      )
      .subscribe(coords => {
        if (coords) {
          this.currentPosition = coords;
          this.findNearestCity(coords.latitude, coords.longitude);
        } else {
          this.isLocating = false;
        }
      });
  }

  findNearestCity(latitude: number, longitude: number): void {
    this.http.get<NearestCityResponse>(`${this.baseUrl}/City/nearest`, {
      params: { latitude: latitude.toString(), longitude: longitude.toString() },
      withCredentials: true
    })
      .subscribe({
        next: (response) => {
          const city = response.city;
          this.cityControl.setValue(city);
          this.selectedCityId = city.id;
          this.useGeolocation = true;
          this.isLocating = false;
          this.resetPagination();
          //this.loadImages(true);
        },
        error: (err) => {
          console.error('Failed to find nearest city:', err);
          this.locationError = 'Не удалось найти ближайший город';
          this.isLocating = false;
        }
      });
  }

  requestGeolocation(): void {
    this.onGeolocationClick();
  }

  toggleGeolocation(): void {
    if (this.useGeolocation && !this.currentPosition) {
      this.onGeolocationClick();
    } else if (!this.useGeolocation) {
      this.selectedCityId = '';
      this.cityControl.setValue('');
    }
    this.resetPagination();
    this.onFilterChange();
  }

  onCityChange(): void {
    if (this.selectedCityId) {
      this.useGeolocation = false;
      this.currentPosition = null;
    }
    this.resetPagination();
    this.onFilterChange();
  }

  toggleFilters(): void {
    this.showFilters = !this.showFilters;
  }

  applyFilters(): void {    
    this.showFilters = false;
    // Новый seed для нового поиска; следующие страницы используют тот же seed.
    this.sortGUID = generateGUID();
    this.resetPagination();
    this.pageStateService.clearState('search');
    this.persistFilters();
    this.loadImages(true);
  }

  onFilterChange(): void {
    this.persistFilters();
    // Можно добавить дебаунс для автоматической загрузки при изменении фильтров
  }

  clearFilters(): void {
    this.ageMin = 18;
    this.ageMax = 80;
    this.persistFilters();
    this.selectedInterests = [];
    this.selectedCityId = '';
    this.cityControl.setValue('');
    this.useGeolocation = false;
    this.radiusKm = 50;
    this.onlySharedInterests = false;
    this.currentPosition = null;
    this.locationError = null;
    this.resetPagination();
    this.pageStateService.clearState('search');
  }

  resetPagination(): void {
    this.currentPage = 1;
    this.hasMore = true;
    this.allImages = [];
  }

  filteredImages(): ImageData[] {
    // Теперь просто возвращаем все загруженные изображения
    // Фильтрация уже происходит на сервере
    return this.allImages;
  }  

  get selectedCityName(): string {
    const city = this.availableCities.find(c => c.id === this.selectedCityId);
    return city?.name || 'Все города';
  }  
}
