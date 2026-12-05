import { Inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, catchError, map, of } from 'rxjs';
import { API_BASE_URL } from '../app.config';

export interface DialogStarter {
  id: string;
  text: string;
  hint?: string;
}

interface DialogStartersResponse {
  starters?: DialogStarter[];
}

@Injectable({ providedIn: 'root' })
export class DialogStartersService {
  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private baseUrl: string
  ) {}

  getStarters(userId: string, participantName?: string | null): Observable<DialogStarter[]> {
    if (!userId) {
      return of(this.fallback(participantName));
    }

    return this.http
      .get<DialogStartersResponse>(`${this.baseUrl}/Chats/dialog-starters/${encodeURIComponent(userId)}`, {
        withCredentials: true
      })
      .pipe(
        map(response => {
          const starters = (response?.starters ?? [])
            .filter(s => !!s && !!s.text?.trim())
            .slice(0, 3);

          return starters.length > 0 ? starters : this.fallback(participantName);
        }),
        catchError(() => of(this.fallback(participantName)))
      );
  }

  private fallback(participantName?: string | null): DialogStarter[] {
    const name = (participantName || '').trim();
    const namePart = name ? `, ${name}` : '';

    return [
      {
        id: 'interest',
        hint: 'Лёгкий старт',
        text: `Привет${namePart}! Чем ты любишь заниматься в свободное время?`
      },
      {
        id: 'profile',
        hint: 'Про знакомство',
        text: 'Что для тебя важно в знакомстве здесь?'
      },
      {
        id: 'mood',
        hint: 'Простой вопрос',
        text: 'Как проходит твой день сегодня?'
      }
    ];
  }
}
