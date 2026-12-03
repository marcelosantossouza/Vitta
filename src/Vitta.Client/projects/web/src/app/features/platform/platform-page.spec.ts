import { slugify } from './platform-page';

describe('slugify', () => {
  it('gera o endereco da corretora a partir do nome', () => {
    expect(slugify('Corretora São João Ltda.')).toBe('corretora-sao-joao-ltda');
    expect(slugify('  ARGleidson  Seguros & Cia ')).toBe('argleidson-seguros-cia');
  });

  it('limita a 40 caracteres sem terminar em hifen', () => {
    const slug = slugify('a'.repeat(39) + ' b');
    expect(slug.length).toBeLessThanOrEqual(40);
    expect(slug.endsWith('-')).toBe(false);
  });
});
