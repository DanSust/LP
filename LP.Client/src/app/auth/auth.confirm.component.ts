import { Component } from "@angular/core";
import { AuthService } from './../services/AuthService';
import { ActivatedRoute } from "@angular/router";
import { Router } from '@angular/router';

@Component({ template: '<p>{{ message }}</p>' })
export class ConfirmComponent {
  message = 'Подтверждаем email…';

  constructor(private authService: AuthService, private route: ActivatedRoute, private router: Router) {
    const token = route.snapshot.queryParamMap.get('token');
    const email = route.snapshot.queryParamMap.get('email');

    if (!token || !email) {
      this.message = 'Ссылка подтверждения неполная. Запросите новое письмо.';
      return;
    }

    this.authService.confirmEmail(token, email).subscribe({
      next: () => {
        const metrika = (window as any).ym;
        if (typeof metrika === 'function') {
          metrika(114378944, 'reachGoal', 'registration_email_confirmed');
        }
        this.message = 'Email подтверждён. Теперь войдите в аккаунт.';
        void this.router.navigate(['/auth'], { queryParams: { confirmed: '1' } });
      },
      error: (error) => {
        this.message = error?.error?.message || 'Не удалось подтвердить email. Запросите новое письмо.';
      }
    });
  }
}
