/** Datas especiais no calendário (#25): sugestão de post para redes e WhatsApp. */
export interface SpecialDate {
  key: string; // "2026-12-25"
  label: string;
  headline: string;
  /** Legenda pronta quando a corretora não tem IA. */
  caption: string;
}

function iso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** N-ésimo domingo do mês (mês de 0 a 11). */
function nthSunday(year: number, month: number, n: number): Date {
  const first = new Date(year, month, 1);
  return new Date(year, month, 1 + ((7 - first.getDay()) % 7) + (n - 1) * 7);
}

/** Domingo de Páscoa (algoritmo de Meeus/Jones/Butcher). */
function easter(year: number): Date {
  const a = year % 19, b = Math.floor(year / 100), c = year % 100, d = Math.floor(b / 4), e = b % 4;
  const f = Math.floor((b + 8) / 25), g = Math.floor((b - f + 1) / 3), h = (19 * a + b - d - g + 15) % 30;
  const i = Math.floor(c / 4), k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = Math.floor((a + 11 * h + 22 * l) / 451);
  const month = Math.floor((h + l - 7 * m + 114) / 31), day = ((h + l - 7 * m + 114) % 31) + 1;
  return new Date(year, month - 1, day);
}

const CAPTIONS: Record<string, string> = {
  'Ano Novo': 'Feliz Ano Novo! Que o novo ano traga saúde, paz e muitas conquistas para você e sua família. Obrigado pela confiança e conte sempre com a gente!',
  'Natal': 'Feliz Natal! Desejamos a você e à sua família um Natal cheio de paz, união e alegria. Obrigado por estar com a gente!',
  'Dia das Mães': 'Feliz Dia das Mães! Nossa homenagem a todas as mães que cuidam, protegem e inspiram todos os dias.',
  'Dia dos Pais': 'Feliz Dia dos Pais! Nossa homenagem aos pais que cuidam e estão presentes em cada fase da família.',
  'Dia do Cliente': 'Hoje é Dia do Cliente e o nosso recado é simples: obrigado por confiar na gente. É um prazer cuidar de você.',
  'Outubro Rosa': 'Outubro Rosa: cuidar de si é um ato de amor. Faça seus exames e incentive as mulheres que você ama a fazer também.',
  'Novembro Azul': 'Novembro Azul: saúde do homem também é prioridade. Faça seus exames de rotina e cuide-se.',
};

export function specialDates(year: number): SpecialDate[] {
  const list: [Date, string, string][] = [
    [new Date(year, 0, 1), 'Ano Novo', 'Feliz Ano Novo!'],
    [new Date(year, 2, 8), 'Dia da Mulher', 'Feliz Dia da Mulher'],
    [easter(year), 'Páscoa', 'Feliz Páscoa!'],
    [nthSunday(year, 4, 2), 'Dia das Mães', 'Feliz Dia das Mães'],
    [nthSunday(year, 7, 2), 'Dia dos Pais', 'Feliz Dia dos Pais'],
    [new Date(year, 8, 15), 'Dia do Cliente', 'Obrigado por confiar na gente'],
    [new Date(year, 9, 1), 'Outubro Rosa', 'Outubro Rosa: cuide-se'],
    [new Date(year, 9, 12), 'Dia das Crianças', 'Feliz Dia das Crianças'],
    [new Date(year, 10, 1), 'Novembro Azul', 'Novembro Azul: cuide-se'],
    [new Date(year, 11, 25), 'Natal', 'Feliz Natal!'],
  ];
  return list.map(([d, label, headline]) => ({ key: iso(d), label, headline, caption: CAPTIONS[label] ?? `${headline} Conte sempre com a gente!` }));
}
