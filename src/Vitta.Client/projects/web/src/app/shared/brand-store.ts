import { inject, Injectable, signal } from '@angular/core';
import { BrandApi, BrandDto } from '@vitta/core';

/** Marca da corretora logada (cor e logo no topo do menu). */
@Injectable({ providedIn: 'root' })
export class BrandStore {
  private readonly api = inject(BrandApi);
  readonly brand = signal<BrandDto | null>(null);
  readonly logoUrl = signal<string | null>(null);
  private loadedVersion: string | null = null;

  load(): void {
    this.api.get().subscribe({
      next: b => {
        this.brand.set(b);
        if (b.logoVersion !== this.loadedVersion) {
          this.loadedVersion = b.logoVersion;
          this.setLogo(null);
          if (b.logoVersion) this.api.logo().subscribe({ next: blob => this.setLogo(URL.createObjectURL(blob)), error: () => undefined });
        }
      },
      error: () => undefined,
    });
  }

  clear(): void {
    this.brand.set(null);
    this.loadedVersion = null;
    this.setLogo(null);
  }

  private setLogo(url: string | null): void {
    const old = this.logoUrl();
    if (old) URL.revokeObjectURL(old);
    this.logoUrl.set(url);
  }
}
