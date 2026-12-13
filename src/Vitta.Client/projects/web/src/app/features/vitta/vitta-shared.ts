import { HealthStatus, TenantStatus } from '@vitta/core';

/** Senha provisoria legivel (sem 0/O, 1/l/I), gerada no navegador com crypto seguro. */
export function generatePassword(length = 12): string {
  const chars = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789';
  const bytes = crypto.getRandomValues(new Uint32Array(length));
  return Array.from(bytes, b => chars[b % chars.length]).join('');
}

/** "Corretora São João Ltda" -> "corretora-sao-joao-ltda" (mesma regra da API: a-z, 0-9 e hifen). */
export function slugify(name: string): string {
  return name
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40)
    .replace(/-+$/g, '');
}

/** "hoje", "ontem", "há 5 dias", "nunca". */
export function ago(iso: string | null | undefined, never = 'nunca'): string {
  if (!iso) return never;
  const days = Math.floor((Date.now() - Date.parse(iso)) / 86_400_000);
  if (days <= 0) return 'hoje';
  if (days === 1) return 'ontem';
  if (days < 60) return `há ${days} dias`;
  return `há ${Math.round(days / 30)} meses`;
}

/** 13/12/2026 14:05 */
export function dateTime(iso: string | null | undefined): string {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

export function statusBadge(status: TenantStatus): string {
  return status === 'Active' ? 'badge--success' : status === 'Trial' ? 'badge--info' : 'badge--danger';
}

export const HEALTH_BADGE: Record<HealthStatus, string> = { ok: 'badge--success', warn: 'badge--warning', error: 'badge--danger', off: '' };
export const HEALTH_LABEL: Record<HealthStatus, string> = { ok: 'Funcionando', warn: 'Atenção', error: 'Com problema', off: 'Desligado' };

/** 1.234.567 */
export function num(value: number | null | undefined): string {
  return (value ?? 0).toLocaleString('pt-BR');
}

/** 1,2 mi / 34 mil (tokens). */
export function compact(value: number | null | undefined): string {
  return new Intl.NumberFormat('pt-BR', { notation: 'compact', maximumFractionDigits: 1 }).format(value ?? 0);
}

/** Link do WhatsApp com DDI 55 (celular salvo so com digitos). */
export function whatsApp(phone: string | null | undefined, text = ''): string | null {
  const digits = (phone ?? '').replace(/\D/g, '');
  if (digits.length < 10) return null;
  const full = digits.startsWith('55') && digits.length > 11 ? digits : `55${digits}`;
  return `https://wa.me/${full}${text ? `?text=${encodeURIComponent(text)}` : ''}`;
}
