import { contrastWithWhite, DEFAULT_BRAND_SUGGESTIONS, looksLikeVitta } from './brand';

describe('marca da corretora', () => {
  it('sugestoes tem texto branco legivel e nao parecem o Vitta', () => {
    for (const s of DEFAULT_BRAND_SUGGESTIONS) {
      expect(contrastWithWhite(s.hex)).toBeGreaterThanOrEqual(4.5);
      expect(looksLikeVitta(s.hex)).toBe(false);
    }
  });

  it('detecta cor clara demais e verde parecido com o do Vitta', () => {
    expect(contrastWithWhite('#ffffff')).toBeCloseTo(1, 1);
    expect(contrastWithWhite('#000000')).toBeCloseTo(21, 0);
    expect(looksLikeVitta('#0f6e5c')).toBe(true);
    expect(looksLikeVitta('#10705e')).toBe(true);
    expect(looksLikeVitta('#334155')).toBe(false);
  });
});

import { validTaxId } from './billing';

describe('validTaxId', () => {
  it('aceita CPF e CNPJ válidos e recusa os inválidos', () => {
    expect(validTaxId('529.982.247-25')).toBe(true);
    expect(validTaxId('11.222.333/0001-81')).toBe(true);
    expect(validTaxId('111.111.111-11')).toBe(false);
    expect(validTaxId('529.982.247-26')).toBe(false);
    expect(validTaxId('123')).toBe(false);
  });
});
