import { Inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../app.config';

export interface PublicProfileListItem {
  id: string;
  slug: string;
  name: string;
  age: number;
  city?: string | null;
  summary: string;
  photoId?: string | null;
  interests: string[];
  isDemo: boolean;
  aiGenerated: boolean;
}

export interface PublicProfileDetail extends PublicProfileListItem {
  description: string;
}

@Injectable({ providedIn: 'root' })
export class ProfileService {
  constructor(
    private readonly http: HttpClient,
    @Inject(API_BASE_URL) private readonly baseUrl: string
  ) {}

  list(city?: string): Observable<PublicProfileListItem[]> {
    let params = new HttpParams().set('pageSize', 100);

    if (city) {
      params = params.set('city', city);
    }

    return this.http.get<PublicProfileListItem[]>(`${this.baseUrl}/Profiles/public`, { params });
  }

  getBySlug(slug: string): Observable<PublicProfileDetail> {
    return this.http.get<PublicProfileDetail>(
      `${this.baseUrl}/Profiles/public/${encodeURIComponent(slug)}`
    );
  }

  /** Фото демо-профиля отдаёт публичный endpoint /Photos/image/{id}. */
  photoSource(item: Pick<PublicProfileListItem, 'photoId'>): string {
    return item.photoId
      ? `${this.baseUrl}/Photos/image/${item.photoId}`
      : '/assets/default-avatar.svg';
  }
}
