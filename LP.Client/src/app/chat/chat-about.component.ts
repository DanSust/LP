import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';

@Component({
  selector: 'app-chat-about',
  standalone: true,
  imports: [CommonModule, RouterModule],
  template: `
    <main class="about-container">
      <article class="about-content">
        <header class="about-header">
          <div class="header-icon" aria-hidden="true">💬</div>
          <div class="header-copy">
            <span class="eyebrow">Made4Love · Чат</span>
            <h1>Правила общения</h1>
            <p>Несколько простых принципов помогут сделать диалог приятным и безопасным.</p>
          </div>
        </header>

        <section class="rules-section">
          <div class="section-heading">
            <span class="section-mark positive" aria-hidden="true">✓</span>
            <div>
              <h2>Основные принципы</h2>
              <p>Относитесь к собеседнику с уважением</p>
            </div>
          </div>
          <ul class="rules-list">
            <li><span class="rule-dot"></span><span>Будьте вежливы и уважайте собеседника</span></li>
            <li><span class="rule-dot"></span><span>Пишите понятно и по делу</span></li>
            <li><span class="rule-dot"></span><span>Отвечайте в разумные сроки</span></li>
            <li><span class="rule-dot"></span><span>Не передавайте личные данные третьим лицам</span></li>
          </ul>
        </section>

        <section class="rules-section">
          <div class="section-heading">
            <span class="section-mark negative" aria-hidden="true">!</span>
            <div>
              <h2>Запрещено</h2>
              <p>Нарушения могут привести к блокировке аккаунта</p>
            </div>
          </div>
          <ul class="rules-list">
            <li><span class="rule-dot negative"></span><span>Оскорбления и угрозы</span></li>
            <li><span class="rule-dot negative"></span><span>Спам и реклама</span></li>
            <li><span class="rule-dot negative"></span><span>Просьбы денег или материальной помощи</span></li>
            <li><span class="rule-dot negative"></span><span>Рассылка непристойного контента</span></li>
            <li><span class="rule-dot negative"></span><span>Пропаганда насилия и нетерпимости</span></li>
          </ul>
        </section>

        <section class="rules-section tips-section">
          <div class="section-heading">
            <span class="section-mark tip" aria-hidden="true">i</span>
            <div>
              <h2>Советы</h2>
              <p>Позаботьтесь о своей безопасности</p>
            </div>
          </div>
          <ul class="rules-list">
            <li><span class="rule-dot tip"></span><span>Используйте жалобу при нарушениях</span></li>
            <li><span class="rule-dot tip"></span><span>Не торопитесь переходить в другие мессенджеры</span></li>
            <li><span class="rule-dot tip"></span><span>Доверяйте, но проверяйте информацию</span></li>
          </ul>
        </section>

        <footer class="about-footer">
          <span class="footer-note">Если чувствуете себя небезопасно, прекратите общение и сообщите нам.</span>
          <a routerLink="/about">Подробнее о сервисе <span aria-hidden="true">→</span></a>
        </footer>
      </article>
    </main>
  `,
  styles: [`
    :host {
      --gradient-top: #557A94;
      --gradient-bottom: #7396AE;
      --text-primary: rgba(255,255,255,.92);
      --text-secondary: rgba(255,255,255,.64);
      --divider-color: rgba(255,255,255,.12);
      display: block;
      height: 100%;
      min-height: 0;
    }

    .about-container {
      box-sizing: border-box;
      width: 100%;
      height: 100%;
      min-height: 0;
      overflow-y: auto;
      padding: 0px 8px 8px 4px;
      display: flex;
      justify-content: center;
      align-items: flex-start;
      color: var(--text-primary);
      background: linear-gradient(to bottom, var(--gradient-top) 0%, var(--gradient-bottom) 100%);
      scrollbar-width: thin;
      scrollbar-color: var(--divider-color) transparent;
    }

    .about-container::-webkit-scrollbar { width: 6px; }
    .about-container::-webkit-scrollbar-track { background: rgba(255,255,255,.05); }
    .about-container::-webkit-scrollbar-thumb { background: var(--divider-color); border-radius: 3px; }

    .about-content {
      box-sizing: border-box;
      width: min(760px, 100%);
      margin: auto;
      padding: clamp(22px, 4vw, 36px);
      background: rgba(255,255,255,.08);
      border: 1px solid var(--divider-color);
      border-radius: 0px;
      box-shadow: 0 12px 32px rgba(0,0,0,.16);
      backdrop-filter: blur(8px);
    }

    .about-header {
      display: flex;
      align-items: center;
      gap: 18px;
      padding-bottom: 26px;
      border-bottom: 1px solid var(--divider-color);
    }

    .header-icon {
      flex: 0 0 54px;
      width: 54px;
      height: 54px;
      display: grid;
      place-items: center;
      border-radius: 17px;
      background: rgba(255,255,255,.12);
      border: 1px solid rgba(255,255,255,.14);
      font-size: 25px;
    }

    .eyebrow {
      display: block;
      margin-bottom: 5px;
      color: rgba(255,255,255,.66);
      font-size: 11px;
      font-weight: 700;
      letter-spacing: .1em;
      text-transform: uppercase;
    }

    h1 { margin: 0; font-size: clamp(24px, 4vw, 30px); line-height: 1.2; font-weight: 650; }
    .header-copy p { margin: 8px 0 0; color: var(--text-secondary); font-size: 14px; line-height: 1.5; }

    .rules-section { padding: 24px 0; border-bottom: 1px solid var(--divider-color); }
    .rules-section:last-of-type { border-bottom: 0; padding-bottom: 20px; }

    .section-heading { display: flex; align-items: center; gap: 13px; margin-bottom: 15px; }
    .section-mark {
      flex: 0 0 34px;
      width: 34px;
      height: 34px;
      display: grid;
      place-items: center;
      border-radius: 11px;
      background: rgba(255,255,255,.1);
      color: var(--text-primary);
      font-size: 16px;
      font-weight: 700;
    }
    .section-mark.positive { color: #b7e5d6; background: rgba(87,190,154,.16); }
    .section-mark.negative { color: #ffc2ce; background: rgba(226,93,117,.16); }
    .section-mark.tip { color: #ffe2a6; background: rgba(255,205,112,.14); }

    h2 { margin: 0; font-size: 16px; font-weight: 600; }
    .section-heading p { margin: 4px 0 0; color: var(--text-secondary); font-size: 12px; line-height: 1.4; }

    .rules-list { list-style: none; display: grid; gap: 8px; margin: 0; padding: 0 0 0 47px; }
    .rules-list li {
      min-height: 38px;
      display: flex;
      align-items: center;
      gap: 11px;
      padding: 9px 12px;
      border: 1px solid rgba(255,255,255,.07);
      border-radius: 10px;
      background: rgba(0,0,0,.08);
      color: rgba(255,255,255,.84);
      font-size: 13px;
      line-height: 1.45;
    }
    .rule-dot { flex: 0 0 7px; width: 7px; height: 7px; border-radius: 50%; background: #9bd5c0; }
    .rule-dot.negative { background: #f39aaa; }
    .rule-dot.tip { background: #f2cf86; }

    .about-footer { display: flex; justify-content: space-between; align-items: center; gap: 16px; padding-top: 20px; }
    .footer-note { max-width: 430px; color: var(--text-secondary); font-size: 12px; line-height: 1.5; }
    .about-footer a {
      flex: 0 0 auto;
      color: rgba(255,255,255,.94);
      font-size: 13px;
      font-weight: 600;
      text-decoration: none;
      transition: color .15s ease, transform .15s ease;
    }
    .about-footer a:hover { color: #fff; transform: translateX(2px); }
    .about-footer a span { margin-left: 4px; }

    @media (max-width: 768px) {
      .about-container { padding: 16px; }
      .about-content { border-radius: 16px; padding: 20px; }
      .about-header { align-items: flex-start; gap: 13px; padding-bottom: 21px; }
      .header-icon { flex-basis: 44px; width: 44px; height: 44px; border-radius: 14px; font-size: 21px; }
      .header-copy p { font-size: 13px; }
      .rules-section { padding: 20px 0; }
      .rules-list { padding-left: 0; }
      .about-footer { align-items: flex-start; flex-direction: column; }
    }
  `]
})
export class ChatAboutComponent { }
