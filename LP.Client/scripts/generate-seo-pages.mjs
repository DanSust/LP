/**
 * Генерирует статические SEO-оболочки для публичных маршрутов Angular SPA.
 *
 * Зачем: nginx отдаёт один и тот же index.html на все маршруты, поэтому
 * поисковый робот без выполнения JS видит только <app-root></app-root>.
 * Скрипт создаёт /about/index.html, /events/index.html, /journal/index.html,
 * /profiles/index.html и 404.html с
 * корректными title, description, canonical, Open Graph и видимым текстом.
 *
 * Запускается после сборки: npm run build (postbuild) или вручную
 * `node scripts/generate-seo-pages.mjs` из каталога LP.Client.
 */
import { access, mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const scriptDir = dirname(fileURLToPath(import.meta.url));
const projectRoot = join(scriptDir, '..');
const site = 'https://made4love.ru';

const distCandidates = [
  join(projectRoot, 'dist', 'LP.Client', 'browser'),
  join(projectRoot, 'dist', 'LP.Client'),
  join(projectRoot, 'dist')
];

const pages = [
  {
    path: '/about',
    output: 'about/index.html',
    title: 'О сервисе Made4Love — знакомства для серьёзных отношений',
    description:
      'Узнайте, как работает Made4Love: проверка совместимости, живой чат, безопасное общение и сообщество людей, которые ищут серьёзные отношения.',
    robots: 'index,follow',
    h1: 'О сервисе Made4Love',
    paragraphs: [
      'Made4Love — российский сервис знакомств для тех, кто ищет не случайное общение, а серьёзные отношения. Мы создаём пространство, где знакомиться легко и безопасно: анкеты, интересы и ценности помогают сразу понять, есть ли между вами что-то большее.',
      'Сервис работает на основе проверки совместимости в реальном времени: алгоритм сопоставляет интересы, образ жизни и то, как люди общаются. А живой чат на SignalR позволяет поддерживать разговор без задержек — где бы вы ни находились.',
      'Мы верим, что технологии должны помогать чувствам, а не заменять их. Поэтому Made4Love — это не бесконечная лента анкет, а бережное пространство для настоящих встреч.'
    ],
    faq: [
      {
        question: 'Как работает проверка совместимости?',
        answer:
          'Алгоритм сопоставляет интересы, образ жизни и манеру общения. Результат показывается в реальном времени, чтобы вы могли сосредоточиться на людях, с которыми действительно есть общее.'
      },
      {
        question: 'Сервис платный?',
        answer:
          'Создать анкету и начать общение можно бесплатно. Дополнительные возможности и участие в розыгрышах появляются по мере активности в сервисе.'
      },
      {
        question: 'Как получить приз за свадьбу?',
        answer:
          'Найдите пару на Made4Love, сыграйте свадьбу и подтвердите событие. Мы свяжемся с вами и расскажем, как получить денежный приз.'
      },
      {
        question: 'Безопасно ли знакомиться на Made4Love?',
        answer:
          'Мы модерируем анкеты, поддерживаем жалобы и напоминаем о правилах безопасного общения. Не передавайте личные данные и деньги незнакомым людям.'
      }
    ],
    jsonLd: [
      {
        '@context': 'https://schema.org',
        '@type': 'AboutPage',
        name: 'О сервисе Made4Love',
        url: `${site}/about`,
        description:
          'Как работает Made4Love: проверка совместимости, живой чат и безопасное общение для серьёзных отношений.',
        inLanguage: 'ru-RU',
        isPartOf: { '@id': `${site}/#website` }
      },
      {
        '@context': 'https://schema.org',
        '@type': 'FAQPage',
        mainEntity: [
          {
            '@type': 'Question',
            name: 'Как работает проверка совместимости?',
            acceptedAnswer: {
              '@type': 'Answer',
              text: 'Алгоритм сопоставляет интересы, образ жизни и манеру общения. Результат показывается в реальном времени, чтобы вы могли сосредоточиться на людях, с которыми действительно есть общее.'
            }
          },
          {
            '@type': 'Question',
            name: 'Сервис платный?',
            acceptedAnswer: {
              '@type': 'Answer',
              text: 'Создать анкету и начать общение можно бесплатно. Дополнительные возможности и участие в розыгрышах появляются по мере активности в сервисе.'
            }
          },
          {
            '@type': 'Question',
            name: 'Как получить приз за свадьбу?',
            acceptedAnswer: {
              '@type': 'Answer',
              text: 'Найдите пару на Made4Love, сыграйте свадьбу и подтвердите событие. Мы свяжемся с вами и расскажем, как получить денежный приз.'
            }
          },
          {
            '@type': 'Question',
            name: 'Безопасно ли знакомиться на Made4Love?',
            acceptedAnswer: {
              '@type': 'Answer',
              text: 'Мы модерируем анкеты, поддерживаем жалобы и напоминаем о правилах безопасного общения. Не передавайте личные данные и деньги незнакомым людям.'
            }
          }
        ]
      }
    ]
  },
  {
    path: '/events',
    output: 'events/index.html',
    title: 'События и встречи — Made4Love',
    description:
      'Афиша Made4Love: реальные встречи, лекции и вечеринки для тех, кто ищет серьёзные отношения.',
    robots: 'index,follow',
    h1: 'События и встречи',
    paragraphs: [
      'Афиша Made4Love — это реальные мероприятия от проверенных организаторов: встречи, лекции, прогулки и вечеринки для тех, кто ищет серьёзные отношения. Мы не публикуем выдуманные события: каждое попадает на сайт после модерации.',
      'Знакомьтесь вживую и находите людей с близкими ценностями. Если вы организуете мероприятие для нашего сообщества — напишите нам, мы рассмотрим публикацию.'
    ],
    jsonLd: [
      {
        '@context': 'https://schema.org',
        '@type': 'CollectionPage',
        name: 'События и встречи Made4Love',
        url: `${site}/events`,
        description:
          'Афиша Made4Love: реальные встречи, лекции и вечеринки для тех, кто ищет серьёзные отношения.',
        inLanguage: 'ru-RU',
        isPartOf: { '@id': `${site}/#website` }
      }
    ]
  },
  {
    path: '/journal',
    output: 'journal/index.html',
    title: 'Журнал Made4Love — отношения, города и события',
    description:
      'Журнал Made4Love: разборы, городские подборки и материалы о знакомствах и отношениях. Редакция проверяет каждый текст и указывает источник.',
    robots: 'index,follow',
    h1: 'Журнал Made4Love',
    paragraphs: [
      'Журнал Made4Love — это редакционные материалы о знакомствах, отношениях и городской жизни. Мы пишем о том, как строить близость, выбирать места для встреч и находить людей с близкими ценностями.',
      'Каждый материал проходит ручную проверку: редактор сверяет факты, указывает первоисточник и подтверждает права на изображение. Мы не публикуем чужие тексты целиком и не выпускаем материалы без модерации. Если черновик подготовлен с помощью ИИ, об этом сообщается в статье.'
    ],
    jsonLd: [
      {
        '@context': 'https://schema.org',
        '@type': 'CollectionPage',
        name: 'Журнал Made4Love',
        url: `${site}/journal`,
        description:
          'Журнал Made4Love: разборы, городские подборки и материалы о знакомствах и отношениях.',
        inLanguage: 'ru-RU',
        isPartOf: { '@id': `${site}/#website` }
      }
    ]
  },
  {
    path: '/profiles',
    output: 'profiles/index.html',
    title: 'Демо-профили Made4Love — анкеты, созданные ИИ',
    description:
      'Публичные демо-профили Made4Love, созданные ИИ: примеры оформления анкеты, интересов и фотографий. Не участвуют в ленте знакомств.',
    robots: 'index,follow',
    h1: 'Демо-профили Made4Love',
    paragraphs: [
      'Здесь собраны демо-профили, созданные искусственным интеллектом. В каталог попадают анкеты, зарегистрированные до 1 ноября 2026 года. Они показывают, как в Made4Love выглядят имя, возраст, город, интересы и описание профиля.',
      'Каждая анкета явно помечена как «Демо-профиль, создан ИИ». Эти анкеты не участвуют в ленте знакомств и нужны только для примера устройства публичного профиля.'
    ],
    jsonLd: [
      {
        '@context': 'https://schema.org',
        '@type': 'CollectionPage',
        name: 'Демо-профили Made4Love',
        url: `${site}/profiles`,
        description:
          'Публичные демо-профили Made4Love, созданные ИИ. Не участвуют в ленте знакомств.',
        inLanguage: 'ru-RU',
        isPartOf: { '@id': `${site}/#website` }
      }
    ]
  },
  {
    path: '/404',
    output: '404.html',
    title: 'Страница не найдена — Made4Love',
    description: 'Запрошенная страница не найдена. Вернитесь на главную Made4Love или посмотрите другие разделы сервиса.',
    robots: 'noindex,nofollow',
    canonical: `${site}/404.html`,
    h1: 'Страница не найдена',
    paragraphs: [
      'Возможно, страница была удалена или адрес введён с ошибкой.',
      'Вернитесь на главную или выберите один из разделов ниже.'
    ],
    jsonLd: []
  }
];

function escapeHtml(value) {
  return String(value)
    .replace(/&/g, '&amp;')
    .replace(/"/g, '&quot;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;');
}

function replaceOrWarn(html, regex, replacement, label) {
  if (!regex.test(html)) {
    console.warn(`[seo] Не найден тег: ${label}`);
    return html;
  }
  return html.replace(regex, replacement);
}

function renderShell(page) {
  const paragraphs = page.paragraphs
    .map((text) => `      <p>${escapeHtml(text)}</p>`)
    .join('\n');

  const faq = page.faq
    ? `
      <h2>Частые вопросы</h2>
${page.faq
  .map(
    (item) => `      <details>
        <summary>${escapeHtml(item.question)}</summary>
        <p>${escapeHtml(item.answer)}</p>
      </details>`
  )
  .join('\n')}`
    : '';

  return `<div class="seo-shell">
      <h1>${escapeHtml(page.h1)}</h1>
${paragraphs}${faq}
      <nav aria-label="Основные страницы">
        <a href="/">Главная</a>
        <a href="/about">О сервисе</a>
        <a href="/events">События</a>
        <a href="/journal">Журнал</a>
        <a href="/auth">Создать анкету</a>
        <a href="/assets/terms.html">Условия</a>
        <a href="/assets/privacy.html">Конфиденциальность</a>
      </nav>
    </div>`;
}

function renderPage(template, page) {
  const url = page.canonical || `${site}${page.path}`;
  let html = template;

  html = replaceOrWarn(html, /<title>[\s\S]*?<\/title>/i, `<title>${escapeHtml(page.title)}</title>`, 'title');
  html = replaceOrWarn(
    html,
    /<meta name="description" content="[^"]*">/i,
    `<meta name="description" content="${escapeHtml(page.description)}">`,
    'description'
  );
  html = replaceOrWarn(
    html,
    /<meta name="robots" content="[^"]*">/i,
    `<meta name="robots" content="${page.robots}">`,
    'robots'
  );
  html = replaceOrWarn(
    html,
    /<link rel="canonical" href="[^"]*">/i,
    `<link rel="canonical" href="${escapeHtml(url)}">`,
    'canonical'
  );
  html = replaceOrWarn(
    html,
    /<meta property="og:title" content="[^"]*">/i,
    `<meta property="og:title" content="${escapeHtml(page.title)}">`,
    'og:title'
  );
  html = replaceOrWarn(
    html,
    /<meta property="og:description" content="[^"]*">/i,
    `<meta property="og:description" content="${escapeHtml(page.description)}">`,
    'og:description'
  );
  html = replaceOrWarn(
    html,
    /<meta property="og:url" content="[^"]*">/i,
    `<meta property="og:url" content="${escapeHtml(url)}">`,
    'og:url'
  );
  html = replaceOrWarn(
    html,
    /<meta property="og:type" content="[^"]*">/i,
    `<meta property="og:type" content="${escapeHtml(page.ogType || 'website')}">`,
    'og:type'
  );
  if (page.image) {
    html = replaceOrWarn(
      html,
      /<meta property="og:image" content="[^"]*">/i,
      `<meta property="og:image" content="${escapeHtml(page.image)}">`,
      'og:image'
    );
    html = replaceOrWarn(
      html,
      /<meta name="twitter:image" content="[^"]*">/i,
      `<meta name="twitter:image" content="${escapeHtml(page.image)}">`,
      'twitter:image'
    );
  }
  html = replaceOrWarn(
    html,
    /<meta name="twitter:title" content="[^"]*">/i,
    `<meta name="twitter:title" content="${escapeHtml(page.title)}">`,
    'twitter:title'
  );
  html = replaceOrWarn(
    html,
    /<meta name="twitter:description" content="[^"]*">/i,
    `<meta name="twitter:description" content="${escapeHtml(page.description)}">`,
    'twitter:description'
  );

  if (page.jsonLd && page.jsonLd.length > 0) {
    const blocks = page.jsonLd
      .map((item) => `<script type="application/ld+json">\n${JSON.stringify(item, null, 2)}\n</script>`)
      .join('\n');
    html = html.replace('</head>', `${blocks}\n</head>`);
  }

  html = replaceOrWarn(
    html,
    /<app-root>[\s\S]*?<\/app-root>/,
    `<app-root>\n${renderShell(page)}\n</app-root>`,
    'app-root'
  );

  return html;
}

async function findDistDir() {
  for (const candidate of distCandidates) {
    try {
      await access(join(candidate, 'index.html'));
      return candidate;
    } catch {
      // пробуем следующий вариант
    }
  }
  return null;
}

async function fetchJson(url) {
  const response = await fetch(url, {
    headers: { 'accept': 'application/json' }
  });
  if (!response.ok) {
    throw new Error(`HTTP ${response.status} for ${url}`);
  }
  return await response.json();
}

function stripHtml(value) {
  return String(value || '')
    .replace(/<[^>]*>/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
}

function truncate(value, maxLength) {
  const text = String(value || '').trim();
  if (text.length <= maxLength) return text;
  return `${text.slice(0, maxLength - 1).trimEnd()}…`;
}

function toIsoDate(value) {
  if (!value) return undefined;
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return undefined;
  return date.toISOString();
}

function bodyToParagraphs(body) {
  const raw = String(body || '').replace(/\r\n/g, '\n').trim();
  if (!raw) return [];
  // If body contains HTML tags, extract text blocks.
  if (/<[a-z][\s\S]*>/i.test(raw)) {
    return raw
      .split(/<\/(?:p|div|li|h[1-6]|article|section|blockquote)>/i)
      .map((part) => stripHtml(part))
      .map((part) => part.trim())
      .filter(Boolean)
      .slice(0, 12);
  }
  return raw
    .split(/\n{2,}/)
    .map((part) => part.replace(/\n/g, ' ').trim())
    .filter(Boolean)
    .slice(0, 12);
}

function buildJournalArticlePage(article) {
  const url = `${site}/journal/${article.slug}`;
  const bodyParagraphs = bodyToParagraphs(article.body);
  const description = truncate(stripHtml(article.summary || bodyParagraphs[0] || article.title), 160);
  const publishedAt = toIsoDate(article.publishedAt);
  const updatedAt = toIsoDate(article.updatedAt) || publishedAt;
  const image = article.heroImageUrl || `${site}/assets/social-preview.jpg`;
  const paragraphs = [article.summary, ...bodyParagraphs]
    .map((p) => stripHtml(p))
    .map((p) => p.trim())
    .filter(Boolean)
    .filter((p, i, arr) => arr.indexOf(p) === i)
    .slice(0, 8);

  return {
    path: `/journal/${article.slug}`,
    output: `journal/${article.slug}/index.html`,
    title: `${article.title} — Журнал Made4Love`,
    description: description || 'Статья журнала Made4Love о знакомствах, отношениях и общении.',
    robots: 'index,follow',
    canonical: url,
    ogType: 'article',
    image: article.heroImageUrl || undefined,
    h1: article.title,
    paragraphs: paragraphs.length > 0 ? paragraphs : ['Материал журнала Made4Love.'],
    jsonLd: [
      {
        '@context': 'https://schema.org',
        '@type': 'Article',
        headline: article.title,
        description: description || undefined,
        image: image ? [image] : undefined,
        datePublished: publishedAt,
        dateModified: updatedAt,
        author: {
          '@type': 'Organization',
          name: article.authorName || 'Редакция Made4Love'
        },
        publisher: { '@id': `${site}/#organization` },
        mainEntityOfPage: url,
        url,
        inLanguage: 'ru-RU',
        isPartOf: { '@id': `${site}/#website` }
      }
    ]
  };
}

async function generateJournalArticlePages(distDir, template) {
  const apiBase = process.env.JOURNAL_API_BASE_URL || process.env.SEO_API_BASE_URL || `${site}/api`;
  const listUrl = `${apiBase.replace(/\/$/, '')}/Journal/public?page=1&pageSize=100`;

  let items;
  try {
    items = await fetchJson(listUrl);
  } catch (error) {
    console.warn(`[seo] Не удалось получить список статей журнала (${listUrl}): ${error?.message || error}`);
    return 0;
  }

  if (!Array.isArray(items) || items.length === 0) {
    console.warn('[seo] Список статей журнала пуст, HTML-страницы статей не созданы.');
    return 0;
  }

  let created = 0;
  for (const item of items) {
    if (!item?.slug || !item?.title) continue;

    let article = item;
    try {
      article = await fetchJson(`${apiBase.replace(/\/$/, '')}/Journal/public/${encodeURIComponent(item.slug)}`);
    } catch (error) {
      console.warn(`[seo] Не удалось получить статью ${item.slug}, использую данные списка: ${error?.message || error}`);
    }

    const page = buildJournalArticlePage(article);
    const html = renderPage(template, page);
    const outputPath = join(distDir, page.output);
    await mkdir(dirname(outputPath), { recursive: true });
    await writeFile(outputPath, html, 'utf8');
    console.log(`[seo] Создано: ${outputPath}`);
    created += 1;
  }

  return created;
}

const distDir = await findDistDir();
if (!distDir) {
  console.error('[seo] Не найден собранный index.html. Сначала выполните сборку Angular.');
  process.exit(1);
}

const template = await readFile(join(distDir, 'index.html'), 'utf8');

for (const page of pages) {
  const html = renderPage(template, page);
  const outputPath = join(distDir, page.output);
  await mkdir(dirname(outputPath), { recursive: true });
  await writeFile(outputPath, html, 'utf8');
  console.log(`[seo] Создано: ${outputPath}`);
}

const articlesCount = await generateJournalArticlePages(distDir, template);
console.log(`[seo] Готово. Статические страницы созданы в ${distDir}. Статей журнала: ${articlesCount}`);
