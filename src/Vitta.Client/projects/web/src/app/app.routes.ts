import { Routes } from '@angular/router';
import { moduleGuard } from './shared/module-guard';
import { adminGuard, authGuard, guestGuard, superAdminGuard, tenantMemberGuard } from '@vitta/core';
import { siteHostMatch } from './features/broker-home/site-host';
import { Shell } from './layout/shell';

export const routes: Routes = [
  // Home da corretora quando o site e aberto pelo endereco dela (ex.: corretora.usevitta.duckdns.org).
  {
    path: '',
    pathMatch: 'full',
    canMatch: [siteHostMatch],
    loadComponent: () => import('./features/broker-home/broker-home').then(m => m.BrokerHome),
  },
  // Tela de abertura (marca + login). Quem ja esta logado vai direto para o painel.
  {
    path: '',
    pathMatch: 'full',
    canActivate: [guestGuard],
    title: 'Vitta — Gestão da sua corretora',
    loadComponent: () => import('./features/landing/landing').then(m => m.Landing),
  },
  {
    path: 'entrar',
    canActivate: [guestGuard],
    title: 'Entrar — Vitta',
    loadComponent: () => import('./features/landing/landing').then(m => m.Landing),
  },
  // Publica: home da corretora em qualquer endereco (e previa para quem esta logado: ?previa=1).
  {
    path: 'corretora',
    loadComponent: () => import('./features/broker-home/broker-home').then(m => m.BrokerHome),
  },
  // Publicas do site da Vitta (#20): cadastro com teste gratis, precos e documentos legais.
  {
    path: 'cadastro',
    canActivate: [guestGuard],
    title: 'Criar conta grátis — Vitta',
    loadComponent: () => import('./features/public-site/signup-page').then(m => m.SignupPage),
  },
  { path: 'precos', title: 'Planos e preços — Vitta', loadComponent: () => import('./features/public-site/pricing-page').then(m => m.PricingPage) },
  { path: 'termos', title: 'Termos de uso — Vitta', data: { doc: 'termos' }, loadComponent: () => import('./features/public-site/legal-page').then(m => m.LegalPage) },
  { path: 'privacidade', title: 'Privacidade — Vitta', data: { doc: 'privacidade' }, loadComponent: () => import('./features/public-site/legal-page').then(m => m.LegalPage) },
  {
    path: 'tratamento-de-dados',
    title: 'Tratamento de dados (LGPD) — Vitta',
    data: { doc: 'tratamento-de-dados' },
    loadComponent: () => import('./features/public-site/legal-page').then(m => m.LegalPage),
  },
  // Publica (sem login): proposta da Vitta para uma corretora (link aleatorio). ?previa=1 = equipe conferindo.
  {
    path: 'proposta/:token',
    title: 'Proposta Vitta',
    loadComponent: () => import('./features/proposal-page/proposal-page').then(m => m.ProposalPage),
  },
  // Area da Vitta: apresentacao em tela cheia (fora do menu).
  {
    path: 'apresentacao',
    title: 'Apresentação — Vitta',
    canActivate: [authGuard, superAdminGuard],
    loadComponent: () => import('./features/vitta/presentation').then(m => m.Presentation),
  },
  // Publica (sem login): pagina de captacao da corretora. ?origem=instagram etc.
  {
    path: 'simular',
    title: 'Seguro de vida — fale com um corretor',
    loadComponent: () => import('./features/lead-page/lead-page').then(m => m.LeadPage),
  },
  // Fora do menu: troca obrigatoria de senha (senha provisoria) e troca voluntaria pelo menu do usuario.
  {
    path: 'trocar-senha',
    canActivate: [authGuard],
    title: 'Trocar senha — Vitta',
    loadComponent: () => import('./features/account/change-password').then(m => m.ChangePassword),
  },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    // A equipe da Vitta (sem corretora) so usa a area da Vitta.
    canActivateChild: [tenantMemberGuard],
    children: [
      // Area da Vitta (equipe da Vitta / superadmin).
      {
        path: 'vitta',
        canActivate: [superAdminGuard],
        children: [
          { path: '', title: 'Área da Vitta', loadComponent: () => import('./features/vitta/vitta-dashboard').then(m => m.VittaDashboard) },
          { path: 'corretoras', title: 'Corretoras — Vitta', loadComponent: () => import('./features/vitta/tenants-page').then(m => m.TenantsPage) },
          { path: 'corretoras/:id', title: 'Corretora — Vitta', loadComponent: () => import('./features/vitta/tenant-detail').then(m => m.TenantDetail) },
          { path: 'seguradoras', title: 'Seguradoras — Vitta', loadComponent: () => import('./features/insurers/insurers').then(m => m.Insurers) },
          { path: 'modelos', title: 'Modelos de planilha — Vitta', loadComponent: () => import('./features/vitta/vitta-templates').then(m => m.VittaTemplates) },
          { path: 'modelos/novo', title: 'Novo modelo — Vitta', data: { library: true }, loadComponent: () => import('./features/import-templates/template-wizard').then(m => m.TemplateWizard) },
          { path: 'modelos/:id', title: 'Editar modelo — Vitta', data: { library: true }, loadComponent: () => import('./features/import-templates/template-wizard').then(m => m.TemplateWizard) },
          { path: 'financeiro', title: 'Financeiro — Vitta', loadComponent: () => import('./features/vitta/vitta-finance').then(m => m.VittaFinance) },
          { path: 'propostas', title: 'Propostas — Vitta', loadComponent: () => import('./features/vitta/proposals-page').then(m => m.ProposalsPage) },
          { path: 'propostas/nova', title: 'Nova proposta — Vitta', loadComponent: () => import('./features/vitta/proposal-editor').then(m => m.ProposalEditor) },
          { path: 'propostas/:id', title: 'Proposta — Vitta', loadComponent: () => import('./features/vitta/proposal-editor').then(m => m.ProposalEditor) },
          { path: 'planos', title: 'Planos — Vitta', loadComponent: () => import('./features/vitta/vitta-plans').then(m => m.VittaPlans) },
          { path: 'ia', title: 'IA — Vitta', loadComponent: () => import('./features/vitta/vitta-ai').then(m => m.VittaAi) },
          { path: 'email', title: 'E-mail — Vitta', loadComponent: () => import('./features/vitta/vitta-services').then(m => m.VittaEmail) },
          { path: 'redes', title: 'Redes sociais — Vitta', loadComponent: () => import('./features/vitta/vitta-services').then(m => m.VittaSocial) },
          { path: 'saude', title: 'Saúde — Vitta', loadComponent: () => import('./features/vitta/vitta-health').then(m => m.VittaHealth) },
          { path: 'equipe', title: 'Equipe Vitta', loadComponent: () => import('./features/vitta/vitta-team').then(m => m.VittaTeam) },
          { path: 'comunicados', title: 'Comunicados — Vitta', loadComponent: () => import('./features/vitta/vitta-team').then(m => m.VittaAnnouncements) },
          { path: 'auditoria', title: 'Auditoria — Vitta', loadComponent: () => import('./features/vitta/vitta-team').then(m => m.VittaAudit) },
        ],
      },
      { path: 'plataforma', redirectTo: 'vitta/corretoras' },
      { path: 'painel', title: 'Painel — Vitta', loadComponent: () => import('./features/dashboard/dashboard').then(m => m.Dashboard) },
      { path: 'dashboard', title: 'Dashboard — Vitta', loadComponent: () => import('./features/portfolio-dashboard/portfolio-dashboard').then(m => m.PortfolioDashboard) },
      { path: 'clientes', title: 'Clientes — Vitta', loadComponent: () => import('./features/clients/client-list').then(m => m.ClientList) },
      { path: 'clientes/novo', title: 'Novo cliente — Vitta', loadComponent: () => import('./features/clients/client-form').then(m => m.ClientForm) },
      { path: 'clientes/:id', title: 'Cliente — Vitta', loadComponent: () => import('./features/clients/client-detail').then(m => m.ClientDetail) },
      { path: 'clientes/:id/editar', title: 'Editar cliente — Vitta', loadComponent: () => import('./features/clients/client-form').then(m => m.ClientForm) },
      { path: 'apolices', title: 'Apólices — Vitta', loadComponent: () => import('./features/policies/policy-list').then(m => m.PolicyList) },
      { path: 'prospeccao', canActivate: [moduleGuard('Growth')], title: 'Prospecção — Vitta', loadComponent: () => import('./features/prospects/prospect-board').then(m => m.ProspectBoard) },
      { path: 'prospeccao/lista', canActivate: [moduleGuard('Growth')], title: 'Prospecção · Lista — Vitta', loadComponent: () => import('./features/prospects/prospect-list').then(m => m.ProspectList) },
      { path: 'prospeccao/importacoes', canActivate: [moduleGuard('Growth')], title: 'Prospecção · Importações — Vitta', loadComponent: () => import('./features/prospects/prospect-imports').then(m => m.ProspectImports) },
      { path: 'indicacoes', title: 'Indicações — Vitta', canActivate: [adminGuard, moduleGuard('Growth')], loadComponent: () => import('./features/referrals/referral-list').then(m => m.ReferralList) },
      { path: 'indicacoes/:id', title: 'Indicação — Vitta', canActivate: [adminGuard, moduleGuard('Growth')], loadComponent: () => import('./features/referrals/referral-report').then(m => m.ReferralReport) },
      { path: 'redes', title: 'Redes sociais e WhatsApp — Vitta', loadComponent: () => import('./features/social/social-page').then(m => m.SocialPage) },
      { path: 'carteira', title: 'Carteira — Vitta', loadComponent: () => import('./features/portfolio/portfolio-page').then(m => m.PortfolioPage) },
      { path: 'analises', title: 'Análises da carteira — Vitta', canActivate: [adminGuard], loadComponent: () => import('./features/portfolio/analyses-page').then(m => m.AnalysesPage) },
      { path: 'carteira/analises', redirectTo: 'analises' },
      { path: 'carteira/:id', title: 'Importação — Vitta', loadComponent: () => import('./features/portfolio/import-detail').then(m => m.ImportDetail) },
      { path: 'modelos', title: 'Modelos de planilha — Vitta', loadComponent: () => import('./features/import-templates/template-list').then(m => m.TemplateList) },
      { path: 'modelos/novo', title: 'Novo modelo — Vitta', loadComponent: () => import('./features/import-templates/template-wizard').then(m => m.TemplateWizard) },
      { path: 'modelos/:id', title: 'Editar modelo — Vitta', loadComponent: () => import('./features/import-templates/template-wizard').then(m => m.TemplateWizard) },
      { path: 'seguradoras', title: 'Seguradoras — Vitta', loadComponent: () => import('./features/insurers/insurers').then(m => m.Insurers) },
      { path: 'configuracoes', title: 'Configurações — Vitta', canActivate: [adminGuard], loadComponent: () => import('./features/settings/settings-page').then(m => m.SettingsPage) },
      { path: 'meu-plano', title: 'Meu plano — Vitta', canActivate: [adminGuard], loadComponent: () => import('./features/plan/my-plan').then(m => m.MyPlan) },
      { path: 'usuarios', title: 'Usuários — Vitta', canActivate: [adminGuard], loadComponent: () => import('./features/users/users-page').then(m => m.UsersPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
