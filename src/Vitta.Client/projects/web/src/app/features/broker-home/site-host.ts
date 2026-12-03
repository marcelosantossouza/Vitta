import { inject } from '@angular/core';
import { CanMatchFn } from '@angular/router';
import { PublicApi } from '@vitta/core';
import { catchError, map, of } from 'rxjs';

/**
 * A raiz (/) mostra a home da corretora quando o site e acessado pelo endereco dela (slug.dominio-da-vitta ou
 * dominio proprio). A API descobre a corretora pelo endereco e avisa em matchedByHost.
 * Com o site desligado, quem abre esse endereco ve "Pagina indisponivel" (nunca o login do Vitta).
 */
export const siteHostMatch: CanMatchFn = () =>
  inject(PublicApi).site().pipe(
    map(s => !!s.matchedByHost),
    catchError(() => of(false)),
  );
