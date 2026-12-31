import { convertToParamMap } from '@angular/router';
import { tabFromUrl } from './settings-tabs';

describe('abas das configurações', () => {
  it('abre a aba do endereço e ignora valor desconhecido', () => {
    expect(tabFromUrl(convertToParamMap({ aba: 'ia' }), null)).toBe('ia');
    expect(tabFromUrl(convertToParamMap({ aba: 'xyz' }), null)).toBe('site');
    expect(tabFromUrl(convertToParamMap({}), null)).toBe('site');
  });

  it('a volta do login da rede e o link antigo abrem Redes sociais', () => {
    expect(tabFromUrl(convertToParamMap({ redes: 'conectado' }), null)).toBe('redes');
    expect(tabFromUrl(convertToParamMap({ redes: 'erro', aba: 'site' }), null)).toBe('redes');
    expect(tabFromUrl(convertToParamMap({}), 'redes-sociais')).toBe('redes');
  });
});
