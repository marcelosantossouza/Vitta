import { ChangeDetectionStrategy, Component, inject, input, OnInit, output, signal } from '@angular/core';
import { problemMessage, SocialApi, SocialPhotoSearchDto, StockPhotoDto } from '@vitta/core';

/** Escolha de foto do banco de imagens (post e cartão de aniversário): sugestões, busca livre e mais opções. */
@Component({
  selector: 'vt-photo-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="finder" (submit)="$event.preventDefault(); find()">
      <input [value]="search()" (input)="search.set($any($event.target).value)" maxlength="100"
        [placeholder]="placeholder()" aria-label="Buscar foto" />
      <button class="btn btn--sm" type="submit">Buscar</button>
    </form>
    @if (results(); as r) {
      @if (!r.enabled) {
        <span class="hint">Fotos indisponíveis: falta configurar o banco de imagens no servidor.</span>
      } @else {
        @if (r.query && !search().trim()) { <span class="hint">Sugestões para "{{ r.query }}"</span> }
        @if (r.photos.length === 0 && !error()) { <span class="hint">Nenhuma foto encontrada. Tente outras palavras.</span> }
        <div class="grid">
          @for (ph of r.photos; track ph.ref) {
            <button type="button" class="option" [disabled]="busy()" (click)="picked.emit(ph)" [title]="ph.alt ?? 'Foto de ' + ph.photographer">
              <img [src]="ph.thumbUrl" [alt]="ph.alt ?? 'Foto de ' + ph.photographer" loading="lazy" referrerpolicy="no-referrer" />
            </button>
          }
        </div>
        @if (r.photos.length > 0) { <button type="button" class="link" [disabled]="busy()" (click)="find(r.page + 1)">Outras opções</button> }
      }
    } @else {
      <div class="grid">@for (i of [1, 2, 3, 4, 5, 6]; track i) { <div class="skeleton option"></div> }</div>
    }
    @if (error(); as message) { <span class="small error-text">{{ message }}</span> }
    @if (busy()) { <span class="hint">Aplicando a foto…</span> }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 0.45rem; width: 100%; }
    .finder { display: flex; gap: 0.4rem; input { flex: 1; min-width: 0; } }
    .grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 0.4rem; }
    .option { aspect-ratio: 1; border: 2px solid transparent; border-radius: 8px; overflow: hidden; padding: 0; cursor: pointer; background: var(--vt-surface-2);
      img { width: 100%; height: 100%; object-fit: cover; display: block; }
      &:hover:not(:disabled), &:focus-visible { border-color: var(--vt-primary); }
      &:disabled { cursor: wait; opacity: 0.6; } }
    .hint { font-size: max(0.8rem, var(--vt-fmin)); color: var(--vt-muted); }
    .error-text { color: var(--vt-danger, #b91c1c); }
    .link { align-self: start; border: 0; background: none; padding: 0; color: var(--vt-primary); font: inherit; font-size: max(0.8125rem, var(--vt-fmin)); font-weight: 600; cursor: pointer; }
    @media (pointer: coarse) { .link { min-height: 38px; } }
  `,
})
export class PhotoPicker implements OnInit {
  private readonly api = inject(SocialApi);

  /** Post: sem texto digitado, usa a busca sugerida pela IA para ele. */
  readonly postId = input<string | null>(null);
  /** Sem post: busca usada enquanto nada foi digitado. */
  readonly defaultQuery = input<string | null>(null);
  readonly placeholder = input('Buscar outra foto (ex.: família na praia)');
  readonly busy = input(false);
  readonly picked = output<StockPhotoDto>();

  protected readonly search = signal('');
  protected readonly results = signal<SocialPhotoSearchDto | null>(null);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.find();
  }

  protected find(page = 1): void {
    this.error.set(null);
    if (page === 1) {
      this.results.set(null);
    }
    this.api.searchPhotos(this.postId(), this.search().trim() || this.defaultQuery(), page).subscribe({
      next: r => this.results.set(r),
      error: err => {
        this.error.set(problemMessage(err));
        this.results.set({ enabled: true, query: '', page, photos: [] });
      },
    });
  }
}
