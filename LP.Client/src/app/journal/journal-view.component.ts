import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, catchError, of, switchMap, takeUntil, tap } from 'rxjs';
import { JournalService, PublicNewsListItem } from '../services/JournalService';
import { SeoService } from '../services/SeoService';
import { SplashScreenComponent } from '../splash/splash.component';
import { AppIconComponent } from '../common/app-icon.component';

@Component({
  selector: 'app-journal-view',
  standalone: true,
  imports: [CommonModule, RouterLink, SplashScreenComponent, AppIconComponent],
  templateUrl: './journal-view.component.html',
  styleUrls: ['./journal-view.component.scss']
})
export class JournalViewComponent implements OnInit, OnDestroy {
  private readonly journalService = inject(JournalService);
  private readonly seoService = inject(SeoService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroy$ = new Subject<void>();

  // 9 карточек на странице; на непоследней последняя карточка — переход на следующую.
  readonly cardsPerPage = 9;

  isLoading = true;
  items: PublicNewsListItem[] = [];
  error: string | null = null;
  currentPage = 1;
  totalPages = 1;
  totalCount = 0;
  hasNextPage = false;
  hasPrevPage = false;
  nextPage = 2;
  prevPage = 1;

  ngOnInit(): void {
    scroll(0, 0);
    this.route.queryParamMap
      .pipe(
        tap((params) => {
          const raw = Number(params.get('page') ?? '1');
          this.currentPage = Number.isFinite(raw) && raw >= 1 ? Math.floor(raw) : 1;
          this.error = null;
          this.isLoading = true;
        }),
        switchMap(() => this.fetchPage(this.currentPage).pipe(
          // не даём ошибке API оборвать подписку на queryParamMap:
          // иначе переходы по страницам перестанут работать
          catchError(() => of(null))
        )),
        takeUntil(this.destroy$)
      )
      .subscribe();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
    this.seoService.removeJsonLd('journal-list-jsonld');
  }

  retry(): void {
    this.isLoading = true;
    this.error = null;
    this.fetchPage(this.currentPage).pipe(takeUntil(this.destroy$)).subscribe();
  }

  private fetchPage(page: number) {
    const articlesPerFullPage = this.cardsPerPage - 1; // 8 статей + карточка «дальше»
    // Смещение в БД должно совпадать со сдвигом статей между страницами (8),
    // иначе на второй странице пропускается хвост первой.
    const request = (requestedPage: number) =>
      this.journalService.list(
        requestedPage,
        this.cardsPerPage,
        undefined,
        articlesPerFullPage * (requestedPage - 1)
      );

    return request(page).pipe(
      switchMap((result) => {
        const totalCount = result.totalCount ?? 0;
        const maxPage = Math.max(1, Math.ceil((totalCount - this.cardsPerPage) / articlesPerFullPage) + 1);
        const effectivePage = Math.min(Math.max(1, page), maxPage);
        // страницу из URL за пределами диапазона догружаем уже корректным offset
        return effectivePage === page ? of(result) : request(effectivePage);
      }),
      tap({
        next: (result) => {
          this.applyPage(result.items ?? [], result.totalCount ?? 0);
          this.isLoading = false;
        },
        error: (error) => {
          console.error('Failed to load journal', error);
          this.error = 'Не удалось загрузить журнал. Попробуйте открыть страницу чуть позже.';
          this.isLoading = false;
        }
      })
    );
  }

  private applyPage(items: PublicNewsListItem[], totalCount: number): void {
    this.totalCount = totalCount;
    const articlesPerFullPage = this.cardsPerPage - 1; // 8 articles + 1 "next" card

    const maxPage = Math.max(1, Math.ceil((totalCount - this.cardsPerPage) / articlesPerFullPage) + 1);
    this.currentPage = Math.min(Math.max(1, this.currentPage), maxPage);
    this.totalPages = maxPage;

    const remaining = Math.max(0, totalCount - articlesPerFullPage * (this.currentPage - 1));
    const isLastPage = remaining <= this.cardsPerPage;
    this.hasNextPage = !isLastPage;
    this.items = isLastPage ? items.slice(0, this.cardsPerPage) : items.slice(0, articlesPerFullPage);

    this.hasPrevPage = this.currentPage > 1;
    this.nextPage = this.currentPage + 1;
    this.prevPage = this.currentPage - 1;
    this.updateSeo();
    scroll(0, 0);
  }

  private updateSeo(): void {
    const isFirstPage = this.currentPage <= 1;
    const pageSuffix = isFirstPage ? '' : ` — страница ${this.currentPage}`;
    const title = `Журнал Made4Love — отношения, города и события${pageSuffix}`;
    const description =
      'Журнал Made4Love: статьи о знакомствах, свиданиях, отношениях и городских событиях. Полезные материалы и анонсы для людей, которые ищут близость.';
    const url = isFirstPage ? '/journal' : `/journal?page=${this.currentPage}`;

    this.seoService.updateMetaTags({
      title,
      description,
      url,
      type: 'website',
      robots: isFirstPage ? 'index,follow' : 'noindex,follow'
    });

    this.seoService.setJsonLd('journal-list-jsonld', {
      '@context': 'https://schema.org',
      '@type': 'CollectionPage',
      name: title,
      url: this.seoService.absoluteUrl(url),
      inLanguage: 'ru-RU',
      isPartOf: {
        '@type': 'WebSite',
        name: 'Made4Love',
        url: this.seoService.absoluteUrl('/')
      },
      mainEntity: {
        '@type': 'ItemList',
        numberOfItems: this.items.length,
        itemListElement: this.items.slice(0, 20).map((item, index) => ({
          '@type': 'ListItem',
          position: index + 1,
          url: this.seoService.absoluteUrl(`/journal/${item.slug}`),
          name: item.title
        }))
      }
    });
  }
}
