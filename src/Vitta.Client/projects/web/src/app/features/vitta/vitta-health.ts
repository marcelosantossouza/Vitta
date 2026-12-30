import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { PlatformApi, PlatformHealthDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { ago, dateTime, HEALTH_BADGE, HEALTH_LABEL } from './vitta-shared';

const JOB_LABELS: Record<string, string> = { digest: 'Resumo diário por e-mail', analysis: 'Análise da carteira com IA', social: 'Publicação nas redes sociais', plans: 'Porte das corretoras', billing: 'Valor das assinaturas' };

/** Saude da plataforma: servicos, backup, teste de restauracao e agendadores. */
@Component({
  selector: 'vt-vitta-health',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div><h1>Saúde da plataforma</h1><p class="subtitle">Serviços, backup e tarefas automáticas.</p></div>
        <button class="btn" type="button" (click)="load()"><vt-icon name="refresh" [size]="16" /> Verificar de novo</button>
      </div>
      @if (data(); as h) {
        <section class="card block">
          <h2><vt-icon name="shield" [size]="18" /> Serviços</h2>
          <ul class="list">
            @for (c of h.checks; track c.key) {
              <li><span class="grow"><strong>{{ c.label }}</strong><br /><small class="muted">{{ c.detail }}</small></span>
                <span [class]="'badge ' + badge[c.status]">{{ label[c.status] }}</span></li>
            }
          </ul>
          <p class="muted small">Verificado em {{ dateTime(h.checkedAt) }}.</p>
        </section>

        <div class="grid-2 sections">
          <section class="card block">
            <h2><vt-icon name="folder" [size]="18" /> Backup do banco</h2>
            @if (h.backup.configured) {
              <dl class="facts">
                <div><dt>Último backup</dt><dd>{{ dateTime(h.backup.lastBackupAt) }} ({{ ago(h.backup.lastBackupAt) }})</dd></div>
                <div><dt>Tamanho</dt><dd>{{ size(h.backup.lastBackupBytes) }}</dd></div>
                <div><dt>Arquivos guardados</dt><dd>{{ h.backup.files }}</dd></div>
              </dl>
            } @else {
              <p class="muted small">A API não enxerga a pasta de backups. Em produção, monte <code>./backups</code> no contêiner da API
                (já está no docker-compose.prod.yml).</p>
            }
            <h3 class="sub">Teste de restauração</h3>
            @if (h.backup.lastRestoreTestAt) {
              <p><span [class]="'badge ' + (h.backup.lastRestoreTestOk ? 'badge--success' : 'badge--danger')">{{ h.backup.lastRestoreTestOk ? 'Restaurou' : 'Falhou' }}</span>
                {{ dateTime(h.backup.lastRestoreTestAt) }} @if (h.backup.lastRestoreTestMessage) { — {{ h.backup.lastRestoreTestMessage }} }</p>
            } @else {
              <p class="muted small">Nenhum teste registrado. Rode <code>scripts/restore-test.sh</code> no servidor (passo a passo em docs/backup-restore.md).</p>
            }
          </section>

          <section class="card block">
            <h2><vt-icon name="clock" [size]="18" /> Tarefas automáticas</h2>
            <ul class="list">
              @for (j of h.jobs; track j.job) {
                <li>
                  <span class="grow"><strong>{{ jobLabel(j.job) }}</strong><br />
                    <small class="muted">Última rodada {{ ago(j.lastRunAt, 'ainda não rodou desde o último reinício') }}</small>
                    @for (e of j.recentErrors; track e.at) { <br /><small class="err">{{ dateTime(e.at) }} — {{ e.message }}</small> }
                  </span>
                  @if (j.recentErrors.length) { <span class="badge badge--warning">{{ j.recentErrors.length }} erro(s)</span> } @else { <span class="badge badge--success">Sem erros</span> }
                </li>
              }
            </ul>
            <p class="muted small">Os erros ficam guardados só até a API reiniciar; o histórico completo está no log do contêiner.</p>
          </section>
        </div>
      } @else { <div class="card skeleton" style="height: 12rem"></div> }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `.sub { margin: 0.4rem 0 0; font-size: 0.95rem; } .err { color: var(--vt-danger); } code { font-size: max(0.85em, var(--vt-fmin)); }`,
})
export class VittaHealth {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly data = signal<PlatformHealthDto | null>(null);
  protected readonly badge = HEALTH_BADGE;
  protected readonly label = HEALTH_LABEL;
  protected readonly dateTime = dateTime;
  protected readonly ago = ago;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.api.health().subscribe({ next: h => this.data.set(h), error: err => this.toast.error(err, 'Não foi possível verificar a saúde.') });
  }

  protected jobLabel(job: string): string {
    return JOB_LABELS[job] ?? job;
  }

  protected size(bytes: number | null): string {
    if (!bytes) return '—';
    return bytes > 1_048_576 ? `${(bytes / 1_048_576).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;
  }
}
