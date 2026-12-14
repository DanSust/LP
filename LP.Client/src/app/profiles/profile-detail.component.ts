import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, catchError, finalize, map, of, switchMap, takeUntil, tap } from 'rxjs';
import { ProfileService, PublicProfileDetail } from '../services/ProfileService';
import { SeoService } from '../services/SeoService';
import { SplashScreenComponent } from '../splash/splash.component';

import { AppIconComponent } from '../common/app-icon.component';
@Component({
  selector: 'app-profile-detail',
  standalone: true,
  imports: [CommonModule, RouterLink, SplashScreenComponent,
    AppIconComponent
  ],
  templateUrl: './profile-detail.component.html',
  styleUrls: ['./profile-detail.component.scss']
})
export class ProfileDetailComponent implements OnInit, OnDestroy {
  private readonly profileService = inject(ProfileService);
  private readonly seoService = inject(SeoService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroy$ = new Subject<void>();

  item: PublicProfileDetail | null = null;
  isLoading = true;
  notFound = false;
  error: string | null = null;

  ngOnInit(): void {
    scroll(0, 0);

    this.route.paramMap
      .pipe(
        map((params) => params.get('slug')?.trim() ?? ''),
        tap((slug) => {
          this.isLoading = true;
          this.notFound = false;
          this.error = null;
          this.item = null;

          this.seoService.updateMetaTags({
            title: 'Демо-профиль — Made4Love',
            description: 'Демо-профиль Made4Love, созданный ИИ.',
            url: `/profiles/${slug}`,
            robots: 'noindex,follow'
          });
        }),
        switchMap((slug) => {
          if (!slug) {
            this.isLoading = false;
            this.notFound = true;
            return of(null);
          }

          return this.profileService.getBySlug(slug).pipe(
            catchError((error: unknown) => {
              if (error instanceof HttpErrorResponse && error.status === 404) {
                this.notFound = true;
              } else {
                console.error('Failed to load public profile', error);
                this.error = 'Не удалось загрузить профиль. Попробуйте обновить страницу.';
              }

              return of(null);
            }),
            finalize(() => {
              this.isLoading = false;
            })
          );
        }),
        takeUntil(this.destroy$)
      )
      .subscribe((item) => {
        this.item = item;

        if (item) {
          this.applySeo(item);
        } else {
          this.applyNotFoundSeo();
        }
      });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
    this.seoService.removeJsonLd('profile-jsonld');
  }

  photoFor(item: PublicProfileDetail): string {
    return this.profileService.photoSource(item);
  }

  ageText(age: number): string {
    const mod10 = age % 10;
    const mod100 = age % 100;

    if (mod10 === 1 && mod100 !== 11) {
      return `${age} год`;
    }

    if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) {
      return `${age} года`;
    }

    return `${age} лет`;
  }

  retry(): void {
    window.location.reload();
  }

  private applySeo(item: PublicProfileDetail): void {
    const path = `/profiles/${item.slug}`;
    const age = this.ageText(item.age);
    const title = `${item.name}, ${age} — демо-профиль Made4Love`;
    const fullDescription =
      item.summary ||
      `Демо-профиль Made4Love, созданный ИИ: ${item.name}, ${age}${item.city ? ', ' + item.city : ''}.`;
    const metaDescription = this.shorten(fullDescription, 160);

    this.seoService.updateMetaTags({
      title,
      description: metaDescription,
      url: path,
      type: 'website',
      image: this.photoFor(item),
      imageAlt: `Демо-профиль ${item.name}`,
      robots: 'index,follow'
    });

    this.seoService.setJsonLd('profile-jsonld', {
      '@context': 'https://schema.org',
      '@type': 'ProfilePage',
      name: title,
      description: fullDescription,
      url: this.seoService.absoluteUrl(path),
      mainEntityOfPage: this.seoService.absoluteUrl(path),
      inLanguage: 'ru-RU',
      isPartOf: {
        '@type': 'WebSite',
        name: 'Made4Love',
        url: this.seoService.absoluteUrl('/')
      },
      mainEntity: {
        '@type': 'Person',
        name: `${item.name}, ${age}`,
        description: fullDescription,
        disambiguatingDescription:
          'Демонстрационная анкета, созданная ИИ; не участвует в ленте знакомств.',
        image: this.seoService.absoluteUrl(this.photoFor(item)),
        knowsAbout: item.interests
      }
    });
  }

  /** Meta-description должен быть коротким, в JSON-LD можно оставить полный текст. */
  private shorten(text: string, maxLength: number): string {
    if (text.length <= maxLength) {
      return text;
    }

    const separator = text.lastIndexOf(' ', maxLength);
    const end = separator > maxLength / 2 ? separator : maxLength;
    return `${text.slice(0, end).trimEnd()}…`;
  }

  private applyNotFoundSeo(): void {
    const slug = this.route.snapshot.paramMap.get('slug') ?? '';
    this.seoService.updateMetaTags({
      title: 'Демо-профиль не найден — Made4Love',
      description: 'Запрошенный демо-профиль не найден или снят с публикации.',
      url: `/profiles/${slug}`,
      robots: 'noindex,nofollow'
    });
    this.seoService.removeJsonLd('profile-jsonld');
  }
}
