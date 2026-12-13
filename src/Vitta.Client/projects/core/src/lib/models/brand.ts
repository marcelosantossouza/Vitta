/** Marca da corretora (#23): cor e logo no site e no topo do menu. */
export interface BrandColorOption {
  name: string;
  hex: string;
}

export interface BrandDto {
  color: string;
  /** Muda quando o logo muda; nulo = sem logo. */
  logoVersion: string | null;
  /** Falso = o primeiro acesso do administrador pergunta. */
  chosen: boolean;
  suggestions: BrandColorOption[];
  vittaColor: string;
  minContrast: number;
  goodContrast: number;
}

function rgb(hex: string): [number, number, number] {
  const h = hex.replace('#', '');
  return [0, 2, 4].map(i => parseInt(h.slice(i, i + 2), 16)) as [number, number, number];
}

/** Contraste do texto branco sobre a cor (1 a 21), mesma conta da API (WCAG). */
export function contrastWithWhite(hex: string): number {
  if (!/^#[0-9a-fA-F]{6}$/.test(hex)) return 1;
  const [r, g, b] = rgb(hex).map(v => {
    const s = v / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  });
  const l = 0.2126 * r + 0.7152 * g + 0.0722 * b;
  return 1.05 / (l + 0.05);
}

function hueSat(hex: string): [number, number] {
  const [r, g, b] = rgb(hex).map(v => v / 255);
  const max = Math.max(r, g, b), min = Math.min(r, g, b), d = max - min;
  if (d === 0) return [0, 0];
  let h = max === r ? 60 * (((g - b) / d) % 6) : max === g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
  if (h < 0) h += 360;
  const l = (max + min) / 2;
  return [h, d / (1 - Math.abs(2 * l - 1))];
}

/** Verde-azulado parecido com o do Vitta (a corretora ficaria parecendo o Vitta). */
export function looksLikeVitta(hex: string, vitta = '#0f6e5c'): boolean {
  if (!/^#[0-9a-fA-F]{6}$/.test(hex)) return false;
  const [h, s] = hueSat(hex);
  const [vh] = hueSat(vitta);
  const diff = Math.abs(h - vh);
  return s >= 0.35 && Math.min(diff, 360 - diff) <= 30;
}

/** Mesmas sugestoes da API (usadas no cadastro pela area da Vitta, antes de a corretora existir). */
export const DEFAULT_BRAND_SUGGESTIONS: BrandColorOption[] = [
  { name: 'Azul', hex: '#1d4ed8' },
  { name: 'Marinho', hex: '#1e3a8a' },
  { name: 'Roxo', hex: '#6d28d9' },
  { name: 'Vinho', hex: '#9f1239' },
  { name: 'Vermelho', hex: '#b91c1c' },
  { name: 'Laranja', hex: '#c2410c' },
  { name: 'Marrom', hex: '#92400e' },
  { name: 'Magenta', hex: '#be185d' },
  { name: 'Grafite', hex: '#334155' },
  { name: 'Índigo', hex: '#4338ca' },
];
