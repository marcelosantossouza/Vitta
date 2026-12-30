import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LEGAL_VERSION_LABEL } from '@vitta/core';
import { map } from 'rxjs';
import { LEGAL_TEXTS, LegalDoc } from './legal-texts';
import { PublicFooter, PublicHeader } from './public-chrome';

/** Termos de uso, política de privacidade e acordo de tratamento de dados (rota define qual). */
@Component({
  selector: 'vt-legal-page',
  imports: [RouterLink, PublicHeader, PublicFooter],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-public-header />
    <main class="wrap">
      <nav class="tabs-legal" aria-label="Documentos">
        @for (d of docs; track d.key) { <a [routerLink]="'/' + d.key" [class.on]="d.key === doc()">{{ d.label }}</a> }
      </nav>
      <article class="card doc">
        <h1>{{ text().title }}</h1>
        <p class="meta">Versão de {{ version }}</p>
        <p class="summary">{{ text().summary }}</p>
        @for (s of text().sections; track s.title) {
          <section><h2>{{ s.title }}</h2>@for (p of s.paragraphs; track $index) { <p>{{ p }}</p> }</section>
        }
      </article>
    </main>
    <vt-public-footer />
  `,
  styles: `
    :host { display: block; min-height: 100vh; background: var(--vt-bg); }
    .wrap { max-width: 860px; margin: 0 auto; padding: 1rem 1.25rem 2rem; display: grid; gap: 1rem; }
    .tabs-legal { display: flex; gap: 0.4rem; flex-wrap: wrap;
      a { padding: 0.6rem 0.85rem; border-radius: 999px; text-decoration: none; color: var(--vt-muted); font-weight: 600; font-size: max(0.9rem, var(--vt-fmin)); border: 1px solid var(--vt-border); background: var(--vt-surface); }
      a.on { background: var(--vt-primary); color: #fff; border-color: var(--vt-primary); } }
    .doc { padding: 1.6rem 1.8rem; line-height: 1.6;
      h1 { margin: 0; font-size: 1.8rem; letter-spacing: -0.02em; }
      .meta { margin: 0.2rem 0 0; color: var(--vt-muted); font-size: max(0.85rem, var(--vt-fmin)); }
      .summary { font-size: 1.02rem; background: var(--vt-primary-soft); padding: 0.8rem 1rem; border-radius: var(--vt-radius-sm); }
      h2 { font-size: 1.05rem; margin: 1.4rem 0 0.3rem; }
      p { margin: 0.4rem 0; } }
    @media (max-width: 520px) { .doc { padding: 1.1rem; } }
  `,
})
export class LegalPage {
  protected readonly doc = toSignal(inject(ActivatedRoute).data.pipe(map(d => d['doc'] as LegalDoc)), { initialValue: 'termos' as LegalDoc });
  protected readonly text = computed(() => LEGAL_TEXTS[this.doc()]);
  protected readonly version = LEGAL_VERSION_LABEL;
  protected readonly docs: { key: LegalDoc; label: string }[] = [
    { key: 'termos', label: 'Termos de uso' }, { key: 'privacidade', label: 'Privacidade' }, { key: 'tratamento-de-dados', label: 'Tratamento de dados' },
  ];
}
