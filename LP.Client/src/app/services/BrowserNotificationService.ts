import { Inject, Injectable, inject } from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../app.config';

interface BrowserNotificationPreference {
  sendBrowserNotifications?: boolean;
}

@Injectable({ providedIn: 'root' })
export class BrowserNotificationService {
  private readonly document = inject(DOCUMENT);
  private enabled = false;
  private preferenceLoaded = false;
  private preferencePromise: Promise<void> | null = null;

  constructor(
    private readonly http: HttpClient,
    private readonly router: Router,
    @Inject(API_BASE_URL) private readonly base: string
  ) {}

  loadPreference(): Promise<void> {
    if (this.preferenceLoaded) {
      return Promise.resolve();
    }
    if (this.preferencePromise) {
      return this.preferencePromise;
    }

    this.preferencePromise = firstValueFrom(
      this.http.get<BrowserNotificationPreference>(`${this.base}/Users/info`, { withCredentials: true })
    )
      .then(preference => {
        this.setEnabled(preference.sendBrowserNotifications === true);
        this.preferenceLoaded = true;
      })
      .catch(() => undefined)
      .finally(() => {
        this.preferencePromise = null;
      });

    return this.preferencePromise;
  }

  setEnabled(enabled: boolean): void {
    this.enabled = enabled;
  }

  async requestPermission(): Promise<boolean> {
    if (typeof Notification === 'undefined') {
      return false;
    }

    if (Notification.permission === 'granted') {
      return true;
    }
    if (Notification.permission === 'denied') {
      return false;
    }

    try {
      return (await Notification.requestPermission()) === 'granted';
    } catch {
      return false;
    }
  }

  showIncomingMessage(chatId: string, sender: string, text: string): void {
    if (!this.enabled
      || !chatId
      || this.document.visibilityState === 'visible'
      || typeof Notification === 'undefined'
      || Notification.permission !== 'granted') {
      return;
    }

    try {
      const notification = new Notification(sender || 'Новое сообщение', {
        body: text.length > 140 ? `${text.slice(0, 137)}…` : text,
        tag: `chat-message-${chatId}`
      });

      notification.onclick = () => {
        this.document.defaultView?.focus();
        void this.router.navigate(['/chat', chatId]);
        notification.close();
      };
    } catch {
      // Браузер может запретить уведомление в текущем контексте.
    }
  }
}
