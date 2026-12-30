import { Pipe, PipeTransform } from '@angular/core';
import {
  changeTypeLabel, formatCpf, formatCurrency, formatDate, formatMonth, formatPercent, policyStatusLabel, prospectStageLabel,
} from '@vitta/core';

@Pipe({ name: 'brl' })
export class BrlPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return formatCurrency(value);
  }
}

@Pipe({ name: 'isoDate' })
export class IsoDatePipe implements PipeTransform {
  transform(value: string | null | undefined, fallback = '—'): string {
    return formatDate(value) || fallback;
  }
}

@Pipe({ name: 'month' })
export class MonthPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatMonth(value);
  }
}

@Pipe({ name: 'cpf' })
export class CpfPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatCpf(value);
  }
}

/** (21) 98888-7777, com ou sem o 55. O que nao for telefone brasileiro aparece como foi digitado. */
@Pipe({ name: 'phone' })
export class PhonePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    let d = (value ?? '').replace(/\D/g, '');
    if (d.length > 11 && d.startsWith('55')) d = d.slice(2);
    return d.length === 10 || d.length === 11 ? `(${d.slice(0, 2)}) ${d.slice(2, -4)}-${d.slice(-4)}` : (value ?? '');
  }
}

@Pipe({ name: 'policyStatus' })
export class PolicyStatusPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return policyStatusLabel(value);
  }
}

@Pipe({ name: 'stage' })
export class StagePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return prospectStageLabel(value);
  }
}

@Pipe({ name: 'changeType' })
export class ChangeTypePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return changeTypeLabel(value);
  }
}

@Pipe({ name: 'pct' })
export class PercentPipe implements PipeTransform {
  transform(value: number | null | undefined, digits = 1): string {
    return formatPercent(value, digits);
  }
}
