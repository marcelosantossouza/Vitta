import { ParamMap } from '@angular/router';
import { IconName } from '../../shared/icon';

export type SettingsTab = 'site' | 'captacao' | 'mensagens' | 'emails' | 'redes' | 'ia';

export const SETTINGS_TABS: { key: SettingsTab; label: string; icon: IconName }[] = [
  { key: 'site', label: 'Site', icon: 'building' },
  { key: 'captacao', label: 'Captação', icon: 'link' },
  { key: 'mensagens', label: 'Mensagens aos clientes', icon: 'cake' },
  { key: 'emails', label: 'E-mails da equipe', icon: 'mail' },
  { key: 'redes', label: 'Redes sociais', icon: 'megaphone' },
  { key: 'ia', label: 'Inteligência artificial', icon: 'sparkles' },
];

/** Aba pedida pelo endereço: ?aba=..., a volta do login das redes (?redes=...) ou o link antigo #redes-sociais. */
export function tabFromUrl(query: ParamMap, fragment: string | null): SettingsTab {
  if (query.has('redes') || fragment === 'redes-sociais') return 'redes';
  return SETTINGS_TABS.find(t => t.key === query.get('aba'))?.key ?? 'site';
}
