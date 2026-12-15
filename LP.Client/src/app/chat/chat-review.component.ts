import { HttpClient } from '@angular/common/http';
import { Component, Input, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../app.config';
import { ConfirmDialogService } from '../common/confirm-dialog.service';
import { ToastService } from '../common/toast.service';

interface ReviewStatus {
  eligible: boolean;
  hasVoted: boolean;
}

interface ReviewCriterion {
  code: string;
  name: string;
}

@Component({
  selector: 'app-chat-review',
  standalone: true,
  template: ''
})
export class ChatReviewComponent {
  @Input() chatId = '';

  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL);
  private readonly dialog = inject(ConfirmDialogService);
  private readonly toast = inject(ToastService);

  async open(): Promise<void> {
    if (!this.chatId) return;

    let status: ReviewStatus;
    try {
      status = await firstValueFrom(this.http.get<ReviewStatus>(`${this.base}/Chats/${this.chatId}/review`));
    } catch {
      this.toast.error('Не удалось проверить возможность голосования');
      return;
    }

    let criteria: ReviewCriterion[];
    try {
      criteria = await firstValueFrom(this.http.get<ReviewCriterion[]>(`${this.base}/Chats/review-criteria`));
    } catch {
      this.toast.error('Не удалось загрузить критерии оценки');
      return;
    }

    if (status.hasVoted) {
      await this.dialog.confirm({
        title: 'Вы уже оценили этот диалог',
        message: 'Повторно отправить оценку нельзя.',
        confirmText: 'Понятно',
        cancelText: 'Закрыть',
        icon: 'star'
      });
      return;
    }

    if (!status.eligible) {
      await this.dialog.confirm({
        title: 'Оценка пока недоступна',
        message: 'Голосование откроется после 24 часов и трёх обычных сообщений от каждого участника.',
        confirmText: 'Понятно',
        cancelText: 'Закрыть',
        icon: 'alert'
      });
      return;
    }

    const result = await this.dialog.ask({
      title: 'Оценить собеседника',
      message: 'Оценка анонимна для собеседника.',
      confirmText: 'Отправить оценку',
      cancelText: 'Отмена',
      tone: 'warning',
      icon: 'star',
      review: {
        criteria: criteria.map(item => ({ key: item.code, label: item.name })),
        tags: [
          { value: '', label: 'Без метки' },
          { value: 'pleasant', label: 'Приятный собеседник' },
          { value: 'fake', label: 'Подозрение на фейк' },
          { value: 'spam', label: 'Спам' }
        ]
      }
    });

    if (!result.confirmed || !result.rating) return;
    try {
      await firstValueFrom(this.http.post(`${this.base}/Chats/${this.chatId}/review`, {
        rating: result.rating,
        criteria: Object.entries(result.criteria ?? {})
          .filter(([, selected]) => selected)
          .map(([code]) => code),
        tag: result.tag || null
      }));
      this.toast.success('Спасибо за оценку');
    } catch (error: any) {
      this.toast.error(error?.error?.error ?? 'Не удалось отправить оценку');
    }
  }
}
