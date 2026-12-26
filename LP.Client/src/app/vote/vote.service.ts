import { Inject, Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, BehaviorSubject, of, delay, tap } from 'rxjs';
import { API_BASE_URL } from './../app.config';
import { getZodiacSign  } from './../common/usefull.utils';
import { Profile } from './vote.model';
import { ToastService } from '../common/toast.service';

export interface VoteAgeFilter {
  ageMin?: number;
  ageMax?: number;
}

@Injectable({ providedIn: 'root' })
export class ProfileService {
 
  constructor(
    private http: HttpClient,
    private toast: ToastService,
    @Inject(API_BASE_URL) private baseUrl: string
  ) { }

  profiles = signal<Profile[]>([]);
  isLoading = signal(false);
  private buffer: Profile[] = [];

  /** Id профиля, который был текущим в ленте /vote — восстанавливаем при возврате. */
  private currentProfileId: string | null = null;

  saveCurrentProfileId(id: string | null): void {
    this.currentProfileId = id;
  }

  getCurrentProfileId(): string | null {
    return this.currentProfileId;
  }

  clearCurrentProfileId(): void {
    this.currentProfileId = null;
  }

  private calculateAge(birthday: string): number {
    if (!birthday) return 0;
    const birthDate = new Date(birthday);
    const today = new Date();
    let age = today.getFullYear() - birthDate.getFullYear();
    const monthDiff = today.getMonth() - birthDate.getMonth();
    if (monthDiff < 0 || (monthDiff === 0 && today.getDate() < birthDate.getDate())) {
      age--;
    }
    return age;
  }

  public clearProfiles(): void {
    this.profiles.set([]);
    this.buffer = [];
    this.lastLoadEmpty = false;
  }

  private lastLoadEmpty = false;

  /** Возрастной фильтр из /search. Если его нет, сервер использует AgeFrom/AgeTo из анкеты. */
  private ageParams(age?: VoteAgeFilter): Record<string, string> {
    const params: Record<string, string> = {};
    if (age?.ageMin && age.ageMin >= 18 && age.ageMin <= 100) {
      params['ageMin'] = String(age.ageMin);
    }
    if (age?.ageMax && age.ageMax >= 18 && age.ageMax <= 100) {
      params['ageMax'] = String(age.ageMax);
    }
    return params;
  }

  // Динамическая подгрузка профилей. firstUserId ставит сохранённый профиль первым.
  loadMoreProfiles(count: number = 5, age?: VoteAgeFilter, firstUserId?: string | null) {
    if (this.isLoading()) return; // Предотвращаем двойную загрузку

    if (this.lastLoadEmpty) {
      console.log('Профилей больше нет на сервере');
      return;
    }

    this.isLoading.set(true);
    console.log(`Загружаем ${count} профилей...`);

    const params: Record<string, string> = { count: String(count), ...this.ageParams(age) };
    if (firstUserId) params['firstUserId'] = firstUserId;

    this.http.get<any>(`${this.baseUrl}/Votes/list`, {
      params,
      withCredentials: true
    })
      .subscribe({
        next: (response) => {
          if (!response || response.length === 0) {
            this.lastLoadEmpty = true; // 🚩 Запоминаем, что профилей больше нет
            this.isLoading.set(false);
            return;
          }

          //console.warn(response);

          const newProfiles: Profile[] = response.map((p: any) => ({
            id: p.id,
            name: p.name,
            city: p.city,
            age: this.calculateAge(p.birthday),
            height: p.height || undefined,
            weight: p.weight || undefined,
            sex: p.sex ?? p.Sex ?? null,
            description: p.description || '',
            zodiac: getZodiacSign(p.birthday),
            compatibility: p.compatibility ?? null,
            photoUrls: p.photos?.map((photo: any) => ({
              id: photo.id,
              path: `${this.baseUrl}/Photos/image/${photo.id}`
            })) || [],
            interests: p.interests?.map((interest: any) => ({
              id: interest.id,
              name: interest.name,
              path: interest.path
            })) || []
          }));

          // Добавляем к текущим профилям
          //this.profiles.update(profiles => [...profiles, ...newProfiles]);
          // Оставляем только те профили, которых еще нет в текущем списке по ID
          // Обновляем список, оставляя только уникальные ID
          this.profiles.update(currentList => {
            const uniqueNew = newProfiles.filter(np =>
              !currentList.some(existing => existing.id === np.id)
            );
            return [...currentList, ...uniqueNew];
          });

          this.isLoading.set(false);
          console.log(`Загружено ${newProfiles.length} профилей. Всего: ${this.profiles().length}`);
          console.log(this.profiles()[0]);
        },
        error: (error) => {
          console.error('Failed to load profiles:', error);
          this.isLoading.set(false);
        }
      });
  }

  loadProfile(id: string) {
    this.http.get<any>(`${this.baseUrl}/Users/view?id=${id}`, { withCredentials: true })
      .subscribe({
        next: (response) => {
          console.log(response);
          const profile: Profile = {
            id: response.id,
            name: response.caption,
            city: response.cityName || '',
            age: this.calculateAge(response.birthday),
            sex: response.sex ?? response.Sex ?? null,
            height: response.height,
            weight: response.weight,
            interests: response.interests,
            description: response.description,
            zodiac: getZodiacSign(response.birthday),
            compatibility: response.compatibility ?? null
            //bio: '',
            //distance: '',
            // Остальные поля могут быть пустыми для публичного профиля
          };
          this.profiles.set([profile]);
          this.http.get<any[]>(`${this.baseUrl}/Photos/user?id=${id}`, { withCredentials: true })
            .subscribe(img => {              
              profile.photoUrls = img.map(photo => ({
                id: photo.id,
                path: `${this.baseUrl}/Photos/image/${photo.id}`
              }));
              
              this.profiles.set([profile]);              
            });
        },
        error: (error) => {
          console.error('Failed to load profile:', error);

          this.profiles.set([{
            id,
            name: 'Ошибка',
            description: 'Пользователь не найден или профиль был удалён.',
            isUnavailable: true,
            photoUrls: [],
            interests: []
          }]);

          this.toast.error('Пользователь не найден');
          
        }
      });
  }

  loadProfiles(count: number = 1, age?: VoteAgeFilter, firstUserId?: string | null) {
    this.loadMoreProfiles(count, age, firstUserId);
  }

  /**
   * Отправляет лайк на сервер. isMutual === true означает, что другая сторона
   * уже поставила лайк и диалог ещё не создан — пора показывать splash.
   */
  likeProfile(id: string): Observable<{ isMutual?: boolean }> {
    return this.http.post<{ isMutual?: boolean }>(
      `${this.baseUrl}/Votes/like/${id}`,
      null,
      { withCredentials: true }
    );
  }

  removeTopProfile(like: boolean = true, needRemove: boolean = true) {
    if (needRemove) {
      this.profiles.update(profiles => profiles.slice(1));
      console.log('removeTopProfile -', this.profiles());
    }

    // Не надо ставить дизлайк — это просто skip.
    // Лайк отправляется отдельно через likeProfile() из VoteComponent,
    // чтобы можно было получить флаг взаимного лайка в ответе.
  }

  addProfiles(newProfiles: Profile[]) {
    //this.profiles.update(profiles => [...profiles, ...newProfiles]);
    this.profiles.update(current => {
      // Оставляем только те профили, которых еще нет в текущем списке по ID
      const uniqueNew = newProfiles.filter(np => !current.some(c => c.id === np.id));
      return [...current, ...uniqueNew];
    });
  }

  /** Временный фикс: переключить пол анкеты. */
  changeSex(id: string): Observable<any> {
    return this.http.post<any>(
      `${this.baseUrl}/Users/update-sex/${id}`,
      null,
      { withCredentials: true }
    );
  }

  /** Временный фикс: подобрать случайное имя для текущего пола анкеты. */
  changeName(id: string): Observable<any> {
    return this.http.post<any>(
      `${this.baseUrl}/Users/update-name/${id}`,
      null,
      { withCredentials: true }
    );
  }

  addToFavorites(id: string) {
    this.changeName(id).subscribe({
      next: () => {
        console.log('Update отправлен');
      },
      error: (error: any) => {
        console.log(error);
      }
    });
  }

  addViewed(id?: string) {    
    this.http.post<any>(this.baseUrl + '/Votes/viewed/' + id, null, { withCredentials: true })
      .subscribe({
        next: () => {
          console.log('Viewed отправлен')
        },
        error: (error: any) => {
          console.log(error);
          return (() => error);
        },
      });
  }
}
