import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService, TenantModule } from '@vitta/core';

/** Recurso fora do plano: administradores vão para "Meu plano" (com o aviso), os demais para o Painel. */
export function moduleGuard(module: TenantModule): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    if (auth.hasModule(module)) return true;
    const router = inject(Router);
    return auth.isAdmin() ? router.createUrlTree(['/meu-plano'], { queryParams: { recurso: module } }) : router.createUrlTree(['/painel']);
  };
}
