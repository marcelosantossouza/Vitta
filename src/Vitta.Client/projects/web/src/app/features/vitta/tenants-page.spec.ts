import { ago, slugify, whatsApp } from './vitta-shared';

describe('slugify', () => {
  it('gera o endereco da corretora a partir do nome', () => {
    expect(slugify('Corretora São João Ltda.')).toBe('corretora-sao-joao-ltda');
    expect(slugify('  Exemplo  Seguros & Cia ')).toBe('exemplo-seguros-cia');
  });

  it('limita a 40 caracteres sem terminar em hifen', () => {
    const slug = slugify('a'.repeat(39) + ' b');
    expect(slug.length).toBeLessThanOrEqual(40);
    expect(slug.endsWith('-')).toBe(false);
  });
});

describe('ago e whatsApp', () => {
  it('descreve o ultimo acesso', () => {
    expect(ago(null)).toBe('nunca');
    expect(ago(new Date().toISOString())).toBe('hoje');
    expect(ago(new Date(Date.now() - 5 * 86_400_000).toISOString())).toBe('há 5 dias');
  });

  it('monta o link do WhatsApp com DDI', () => {
    expect(whatsApp('11999990000')).toBe('https://wa.me/5511999990000');
    expect(whatsApp('123')).toBeNull();
  });
});
