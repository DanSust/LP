import { Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { interval } from 'rxjs';
import { MatStepperModule } from '@angular/material/stepper';
import { AppIconComponent } from '../common/app-icon.component';
import { ToastService } from '../common/toast.service';
import { ChatService } from '../services/ChatService';
import {
  MeetingRoute,
  MeetingRouteService,
  MeetingRouteStepKey
} from '../services/meeting-route.service';

/** Идеи для встречи: три последовательных шага с выбором вариантов. */
@Component({
  selector: 'app-meeting-route',
  standalone: true,
  imports: [CommonModule, AppIconComponent, MatStepperModule],
  templateUrl: './meeting-route.component.html',
  styleUrl: './meeting-route.component.scss'
})
export class MeetingRouteComponent implements OnInit {
  partnerId = input.required<string>();
  partnerName = input<string | null>(null);
  inline = input(false);

  close = output<void>();
  skip = output<void>();
  startChat = output<void>();

  private readonly service = inject(MeetingRouteService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly toast = inject(ToastService);
  private readonly chatService = inject(ChatService);

  route = signal<MeetingRoute | null>(null);
  stepIndex = signal(0);
  showSummary = signal(false);
  isWaiting = signal(false);
  hasStarted = signal(false);
  private isEditing = false;
  isLoading = signal(true);
  isSaving = signal(false);
  isPolling = signal(false);
  hint = signal<string | null>(null);

  partnerCompleted = computed(() => {
    const route = this.route();
    return !!route && route.steps.every(step => route.partnerAnswered[step.key] === true);
  });

  currentStep = computed(() => this.route()?.steps[this.stepIndex()] ?? null);
  stepLabel(index: number): string {
    return index === 0 ? 'Тема' : index === 1 ? 'Вопрос' : index === 2 ? 'Формат встречи' : 'Финиш';
  }

  onStepperSelection(index: number): void {
    if (this.showSummary() || this.isWaiting()) {
      this.isEditing = true;
      this.showSummary.set(false);
      this.isWaiting.set(false);
    }
    this.stepIndex.set(index);
    this.hint.set(null);
  }
  selectedOptionId = computed(() => {
    const step = this.currentStep();
    return step ? (this.route()?.myChoices[step.key] ?? null) : null;
  });

  ngOnInit(): void {
    this.refresh(false);

    // Пока экран открыт, подхватываем выбор второй половины пары.
    interval(8000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        if (!this.isLoading() && !this.isSaving() && !this.isPolling()) {
          this.refresh(true);
        }
      });
  }

  refresh(silent: boolean): void {
    if (silent) {
      this.isPolling.set(true);
    } else {
      this.isLoading.set(true);
      this.hint.set(null);
    }
    this.service.getRoute(this.partnerId()).subscribe({
      next: route => {
        this.route.set(route);
        if (Object.values(route.myChoices).some(choice => !!choice)) {
          this.hasStarted.set(true);
        }
        this.isLoading.set(false);
        this.isPolling.set(false);
        if (this.allStepsChosen(route) && !this.isEditing) {
          this.syncCompletionState(route);
          void this.chatService.notifyMeetingRouteProgress(this.partnerId());
        }
      },
      error: () => {
        this.isLoading.set(false);
        this.isPolling.set(false);
        if (!silent) {
          this.toast.error('Не удалось загрузить маршрут. Попробуйте ещё раз.');
          this.close.emit();
        }
      }
    });
  }

  selectOption(optionId: string): void {
    const step = this.currentStep();
    if (!step || this.isSaving()) return;

    this.isSaving.set(true);
    this.hint.set(null);
    this.service.choose(this.partnerId(), step.key, optionId).subscribe({
      next: route => {
        this.route.set(route);
        this.isSaving.set(false);
      },
      error: () => {
        this.isSaving.set(false);
        this.toast.error('Не удалось сохранить выбор. Попробуйте ещё раз.');
      }
    });
  }

  startRoute(): void {
    this.hasStarted.set(true);
  }

  goToStep(index: number): void {
    if (this.showSummary()) {
      this.isEditing = true;
    }
    this.showSummary.set(false);
    this.isWaiting.set(false);
    this.stepIndex.set(index);
    this.hint.set(null);
  }

  onBack(): void {
    if (this.showSummary()) {
      this.showSummary.set(false);
      return;
    }
    if (this.stepIndex() > 0) {
      this.stepIndex.update(i => i - 1);
      this.hint.set(null);
    } else {
      this.close.emit();
    }
  }

  onNext(): void {
    if (this.stepIndex() === 3) {
      const route = this.route();
      if (route && this.allStepsChosen(route)) {
        this.finishMyPart(route);
      }
      return;
    }

    const step = this.currentStep();
    if (!step) return;

    if (!this.route()?.myChoices[step.key]) {
      this.hint.set('Выберите один из вариантов');
      return;
    }

    this.hint.set(null);
    if (this.stepIndex() < 2) {
      this.stepIndex.update(i => i + 1);
    } else if (this.stepIndex() === 2) {
      this.stepIndex.set(3);
    }
  }

  onEditChoice(): void {
    this.isEditing = true;
    this.isWaiting.set(false);
    this.goToStep(2);
  }

  editMyChoices(): void {
    this.isEditing = true;
    this.isWaiting.set(false);
    this.showSummary.set(false);
    this.stepIndex.set(0);
  }

  optionTitle(stepKey: MeetingRouteStepKey, optionId: string | null | undefined): string {
    if (!optionId) return '—';
    const step = this.route()?.steps.find(s => s.key === stepKey);
    return step?.options.find(o => o.id === optionId)?.title ?? '—';
  }

  summaryNote(stepKey: MeetingRouteStepKey): string {
    const route = this.route();
    if (!route) return '';
    const myChoice = route.myChoices[stepKey];
    const revealed = route.revealed[stepKey];

    if (!myChoice) return 'Выберите вариант';

    if (stepKey === 'place') {
      if (route.placesMatched) return 'Вы выбрали одно место · адрес обсудите в чате';
      if (route.partnerAnswered[stepKey]) {
        return `Вы: «${this.optionTitle(stepKey, myChoice)}» · Собеседник: «${this.optionTitle(stepKey, route.partnerChoices[stepKey])}». Можно договориться в чате.`;
      }
      return 'Ждём выбора собеседника';
    }

    if (revealed) {
      const partnerChoice = route.partnerChoices[stepKey];
      const myTitle = this.optionTitle(stepKey, myChoice);
      if (!partnerChoice || partnerChoice === myChoice) {
        return `Вы оба выбрали «${myTitle}»`;
      }
      return `Вы: «${myTitle}» · Собеседник: «${this.optionTitle(stepKey, partnerChoice)}»`;
    }

    return 'Ответы откроются одновременно';
  }

  private allStepsChosen(route: MeetingRoute): boolean {
    return route.myChoices['topic'] != null
      && route.myChoices['question'] != null
      && route.myChoices['place'] != null;
  }

  private finishMyPart(route: MeetingRoute): void {
    this.isEditing = false;
    this.stepIndex.set(3);
    this.syncCompletionState(route);
    void this.chatService.notifyMeetingRouteProgress(this.partnerId());
  }

  private syncCompletionState(route: MeetingRoute): void {
    if (!this.allStepsChosen(route)) {
      this.isWaiting.set(false);
      this.showSummary.set(false);
      return;
    }

    const partnerDone = route.steps.every(step => route.partnerAnswered[step.key] === true);
    this.stepIndex.set(3);
    this.isWaiting.set(!partnerDone);
    this.showSummary.set(partnerDone);
  }
}
