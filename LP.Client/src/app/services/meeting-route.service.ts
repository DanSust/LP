import { Inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../app.config';

export type MeetingRouteStepKey = 'topic' | 'question' | 'place';

export interface MeetingRouteOption {
  id: string;
  title: string;
  subtitle: string;
}

export interface MeetingRouteStep {
  key: MeetingRouteStepKey;
  title: string;
  subtitle: string;
  icon: string;
  options: MeetingRouteOption[];
}

export interface MeetingRoute {
  partnerName: string;
  cityHint: string;
  personalNote: string;
  steps: MeetingRouteStep[];
  myChoices: Partial<Record<MeetingRouteStepKey, string>>;
  partnerChoices: Partial<Record<MeetingRouteStepKey, string | null>>;
  partnerAnswered: Partial<Record<MeetingRouteStepKey, boolean>>;
  revealed: Partial<Record<MeetingRouteStepKey, boolean>>;
  placesMatched: boolean;
}

@Injectable({ providedIn: 'root' })
export class MeetingRouteService {
  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private baseUrl: string
  ) {}

  getRoute(partnerId: string): Observable<MeetingRoute> {
    return this.http.get<MeetingRoute>(
      `${this.baseUrl}/Chats/meeting-route/${encodeURIComponent(partnerId)}`,
      { withCredentials: true }
    );
  }

  choose(partnerId: string, step: MeetingRouteStepKey, optionId: string): Observable<MeetingRoute> {
    return this.http.post<MeetingRoute>(
      `${this.baseUrl}/Chats/meeting-route/${encodeURIComponent(partnerId)}`,
      { step, optionId },
      { withCredentials: true }
    );
  }
}
