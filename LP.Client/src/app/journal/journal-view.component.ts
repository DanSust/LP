import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, of, switchMap, takeUntil, tap } from 'rxjs';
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

  readonly cardsPerPage = 9;

  isLoading = true;
  allItems: PublicNewsListItem[] = [];
  items: PublicNewsListItem[] = [];
  error: string | null = null;
  currentPage = 1;
  totalPages = 1;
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
        }),
        switchMap(() => {
          if (this.allItems.length > 0) {
            this.applyPage();
            this.isLoading = false;
            return of(this.allItems);
          }

          this.isLoading = true;
          return this.journalService.list().pipe(
            tap({
              next: (items) => {
                this.allItems = items;
                this.applyPage();
                this.isLoading = false;
              },
              error: (error) => {
                console.error('Failed to load journal', error);
                this.error = 'Не удалось загрузить журнал. Попробуйте открыть страницу чуть позже.';
                this.isLoading = false;
              }
            })
          );
        }),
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
    this.allItems = [];
    this.isLoading = true;
    this.error = null;
    this.journalService.list().pipe(takeUntil(this.destroy$)).subscribe({
      next: (items) => {
        this.allItems = items;
        this.applyPage();
        this.isLoading = false;
      },
      error: (error) => {
        console.error('Failed to load journal', error);
        this.error = 'Не удалось загрузить журнал. Попробуйте открыть страницу чуть позже.';
        this.isLoading = false;
      }
    });
  }

  private applyPage(): void {
    const total = this.allItems.length;
    if (total <= this.cardsPerPage) {
      this.currentPage = 1;
      this.totalPages = 1;
      this.hasNextPage = false;
      this.hasPrevPage = false;
      this.nextPage = 2;
      this.prevPage = 1;
      this.items = this.allItems;
      this.updateSeo();
      return;
    }

    // Each non-last page shows (cardsPerPage - 1) articles + 1 "next page" card.
    const articlesPerFullPage = this.cardsPerPage - 1;
    const maxPage = Math.max(1, Math.ceil((total - this.cardsPerPage) / articlesPerFullPage) + 1);
    this.currentPage = Math.min(Math.max(1, this.currentPage), maxPage);
    this.totalPages = maxPage;

    const offset = articlesPerFullPage * (this.currentPage - 1);
    const remaining = total - offset;
    const isLastPage = remaining <= this.cardsPerPage;
    const count = isLastPage ? remaining : articlesPerFullPage;

    this.items = this.allItems.slice(offset, offset + count);
    this.hasNextPage = !isLastPage;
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
