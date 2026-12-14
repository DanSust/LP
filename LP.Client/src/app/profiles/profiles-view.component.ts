import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { BaseComponent } from '../common/base.component';
import { ProfileService, PublicProfileListItem } from '../services/ProfileService';
import { SeoService } from '../services/SeoService';
import { SplashScreenComponent } from '../splash/splash.component';

import { AppIconComponent } from '../common/app-icon.component';
@Component({
  selector: 'app-profiles-view',
  standalone: true,
  imports: [CommonModule, RouterLink, SplashScreenComponent,
    AppIconComponent
  ],
  templateUrl: './profiles-view.component.html',
  styleUrls: ['./profiles-view.component.scss']
})
export class ProfilesViewComponent extends BaseComponent {
  private readonly profileService = inject(ProfileService);
  private readonly seoService = inject(SeoService);

  items: PublicProfileListItem[] = [];
  error: string | null = null;

  protected override onInit(): void {
    scroll(0, 0);
    this.updateSeo();
  }

  protected override onDestroy(): void {
    this.seoService.removeJsonLd('profiles-list-jsonld');
  }

  protected override onLoadStart(): void {
    this.error = null;
  }

  protected override onLoadError(error: unknown): void {
    console.error('Failed to load public profiles', error);
    this.error = 'Не удалось загрузить демо-профили. Попробуйте обновить страницу.';
  }

  retry(): void {
    void this.reload();
  }

  photoFor(item: PublicProfileListItem): string {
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

  protected LoadData(): Observable<PublicProfileListItem[]> {
    return this.profileService.list().pipe(
      tap((items) => {
        this.items = items;
        this.updateSeo();
      })
    );
  }

  private updateSeo(): void {
    const title = 'Демо-профили Made4Love — анкеты, созданные ИИ';
    const description =
      'Публичные демо-профили Made4Love, созданные ИИ. Показываем, как выглядят анкета, интересы и фотографии в сервисе. Анкеты созданы до 1 ноября 2026 года и не участвуют в ленте знакомств.';

    this.seoService.updateMetaTags({
      title,
      description,
      url: '/profiles',
      type: 'website',
      robots: 'index,follow'
    });

    this.seoService.setJsonLd('profiles-list-jsonld', {
      '@context': 'https://schema.org',
      '@type': 'CollectionPage',
      name: title,
      description,
      url: this.seoService.absoluteUrl('/profiles'),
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
          url: this.seoService.absoluteUrl(`/profiles/${item.slug}`),
          name: `${item.name}, ${this.ageText(item.age)}`
        }))
      }
    });
  }
}
