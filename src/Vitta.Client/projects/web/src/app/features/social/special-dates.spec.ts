import { specialDates } from './special-dates';

describe('specialDates', () => {
  it('calcula datas móveis', () => {
    const d = Object.fromEntries(specialDates(2026).map(s => [s.label, s.key]));
    expect(d['Páscoa']).toBe('2026-04-05');
    expect(d['Dia das Mães']).toBe('2026-05-10');
    expect(d['Dia dos Pais']).toBe('2026-08-09');
    expect(d['Natal']).toBe('2026-12-25');
    expect(Object.fromEntries(specialDates(2027).map(s => [s.label, s.key]))['Páscoa']).toBe('2027-03-28');
  });
});
