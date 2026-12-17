import { Inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../app.config';

export interface PublicNewsListItem {
  id: string;
  slug: string;
  title: string;
  summary?: string | null;
  topic?: string | null;
  tags: string[];
  city?: string | null;
  heroImageUrl?: string | null;
  authorName?: string | null;
  aiGenerated: boolean;
  publishedAt?: string | null;
}

export interface PublicNewsDetail extends PublicNewsListItem {
  body: string;
  imageLicense?: string | null;
  sourceName?: string | null;
  sourceUrl?: string | null;
  originalTitle?: string | null;
  sourcePublishedAt?: string | null;
  updatedAt?: string | null;
}

export interface PublicNewsPage {
  items: PublicNewsListItem[];
  totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class JournalService {
  constructor(
    private readonly http: HttpClient,
    @Inject(API_BASE_URL) private readonly baseUrl: string
  ) {}

  list(page = 1, pageSize = 9, topic?: string, offset?: number): Observable<PublicNewsPage> {
    let params = new HttpParams()
      .set('page', page)
      .set('pageSize', pageSize);

    if (offset !== undefined) {
      params = params.set('offset', offset);
    }

    if (topic) {
      params = params.set('topic', topic);
    }

    return this.http.get<PublicNewsPage>(`${this.baseUrl}/Journal/public`, { params });
  }

  getBySlug(slug: string): Observable<PublicNewsDetail> {
    return this.http.get<PublicNewsDetail>(
      `${this.baseUrl}/Journal/public/${encodeURIComponent(slug)}`
    );
  }
}
