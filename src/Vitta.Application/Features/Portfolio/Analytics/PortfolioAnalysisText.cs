using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Vitta.Application.Abstractions.Notifications;
using Vitta.Domain.Portfolio;

namespace Vitta.Application.Features.Portfolio.Analytics;

/// <summary>Rotulos e formatos em portugues usados no texto para a IA e no e-mail.</summary>
public static class PortfolioText
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Money(decimal value) => value.ToString("C", PtBr);
    public static string Month(DateOnly month) => $"{PtBr.DateTimeFormat.GetAbbreviatedMonthName(month.Month).TrimEnd('.')}/{month.Year}";
    public static string Percent(decimal value) => value.ToString("0.#", PtBr) + "%";

    public static string Variation(decimal current, decimal previous, bool money = true)
    {
        var diff = current - previous;
        var sign = diff > 0 ? "+" : diff < 0 ? "−" : "";
        var abs = Math.Abs(diff);
        var value = money ? Money(abs) : abs.ToString("0.##", PtBr);
        return previous == 0 ? $"{sign}{value}" : $"{sign}{value} ({sign}{Percent(Math.Round(abs / previous * 100m, 1))})";
    }

    public static string Category(OccurrenceCategory? category) => category switch
    {
        OccurrenceCategory.PlanMigration => "Migração de plano / nova apólice",
        OccurrenceCategory.PolicyChange => "Alteração de apólice ou convênio",
        OccurrenceCategory.CancelledByClient => "Cancelamento pelo cliente",
        OccurrenceCategory.NonPayment => "Inadimplência",
        OccurrenceCategory.BrokerChange => "Troca de corretor",
        OccurrenceCategory.Death => "Falecimento",
        OccurrenceCategory.Other => "Outro",
        _ => "Sem explicação",
    };

    public static string Impact(OccurrenceImpact? impact) => impact switch
    {
        OccurrenceImpact.Deferral => "adiamento",
        OccurrenceImpact.Loss => "perda",
        _ => "sem explicação",
    };
}

/// <summary>
/// Numeros da carteira em texto para a IA comentar. Sem CPF e sem nomes: clientes viram "Cliente 1", "Cliente 2"
/// (o e-mail mostra os nomes reais a partir das mesmas listas).
/// </summary>
public static class PortfolioAnalysisFacts
{
    public static string Build(PortfolioMetricsDto m, DateOnly today)
    {
        var t = new StringBuilder();
        var c = m.Current!;
        var p = m.Previous;
        var value = m.RankedBy == "commission" ? "comissão" : "prêmio";
        t.AppendLine($"Data de hoje: {today:dd/MM/yyyy}. Último mês importado: {PortfolioText.Month(c.Month)}.");
        if (c.CarriedInsurers.Count > 0)
        {
            t.AppendLine($"Sem importação neste mês (valem os números do mês anterior): {string.Join(", ", c.CarriedInsurers)}.");
        }

        t.AppendLine().AppendLine("MÊS ATUAL x ANTERIOR");
        t.AppendLine($"Apólices: {c.Policies}{(p is null ? "" : $" (antes {p.Policies})")}; clientes: {c.Clients}{(p is null ? "" : $" (antes {p.Clients})")}");
        t.AppendLine($"Prêmio mensal: {PortfolioText.Money(c.Premium)}{(p is null ? "" : $" (variação {PortfolioText.Variation(c.Premium, p.Premium)})")}");
        if (c.Commission is { } commission)
        {
            var vs = p?.Commission is { } pc ? $" (variação {PortfolioText.Variation(commission, pc)})" : "";
            t.AppendLine($"Comissão do mês: {PortfolioText.Money(commission)}{vs}");
        }

        t.AppendLine($"Ticket médio (prêmio por apólice): {PortfolioText.Money(c.AverageTicket)}{(p is null ? "" : $" (antes {PortfolioText.Money(p.AverageTicket)})")}");
        t.AppendLine($"Entradas: {c.Entered}. Saídas: {c.Left} = {c.LeftLoss} perda(s) real(is), {c.LeftDeferred} adiamento(s), {c.LeftUnexplained} sem explicação.");
        if (c.Left > 0)
        {
            t.AppendLine($"Valor ({value}) das saídas: perda {PortfolioText.Money(c.LostCommission)}, adiada {PortfolioText.Money(c.DeferredCommission)}, sem explicação {PortfolioText.Money(c.UnexplainedCommission)}.");
        }

        t.AppendLine().AppendLine($"EVOLUÇÃO ({m.Series.Count} meses)");
        foreach (var s in m.Series)
        {
            var monthCommission = s.Commission is { } x ? $", comissão {PortfolioText.Money(x)}" : "";
            t.AppendLine($"{PortfolioText.Month(s.Month)}: {s.Policies} apólices, prêmio {PortfolioText.Money(s.Premium)}{monthCommission}, ticket {PortfolioText.Money(s.AverageTicket)}, +{s.Entered} / −{s.Left} (perda {s.LeftLoss}, adiamento {s.LeftDeferred}, sem explicação {s.LeftUnexplained})");
        }

        if (m.ExitsByCategory.Count > 0)
        {
            t.AppendLine().AppendLine("SAÍDAS DO PERÍODO POR CATEGORIA");
            foreach (var g in m.ExitsByCategory)
            {
                t.AppendLine($"{PortfolioText.Category(g.Category)} ({PortfolioText.Impact(g.Impact)}): {g.Count}, {value} {PortfolioText.Money(g.Commission)}");
            }
        }

        if (m.NextMonth is { Returning: > 0 } n)
        {
            t.AppendLine().AppendLine($"PRÓXIMO MÊS ({PortfolioText.Month(n.Month)})");
            t.AppendLine($"{n.Returning} adiamento(s) devem voltar; receita esperada informada: {PortfolioText.Money(n.Expected)}" +
                (n.WithoutValue > 0 ? $" ({n.WithoutValue} sem valor informado)" : "") +
                (n.Projected is { } proj ? $". Comissão projetada: {PortfolioText.Money(proj)} (atual + o que volta)." : "."));
        }

        t.AppendLine().AppendLine($"CONCENTRAÇÃO POR SEGURADORA (% da {value})");
        foreach (var s in m.ByInsurer)
        {
            t.AppendLine($"{s.Label}: {PortfolioText.Percent(s.Percent)} ({s.Policies} apólices)");
        }

        t.AppendLine().AppendLine($"5 CLIENTES MAIS IMPORTANTES (por {value})");
        var n0 = 0;
        foreach (var x in m.TopClients)
        {
            t.AppendLine($"Cliente {++n0}: {PortfolioText.Money(x.Value)} ({x.Policies} apólice(s))");
        }

        t.AppendLine().AppendLine($"5 CLIENTES MENOS IMPORTANTES (por {value})");
        foreach (var x in m.BottomClients)
        {
            t.AppendLine($"Cliente {++n0}: {PortfolioText.Money(x.Value)} ({x.Policies} apólice(s))");
        }

        t.AppendLine().AppendLine($"Apólices fazendo aniversário nos próximos {PortfolioMetricsCalculator.AnniversaryDays} dias: {m.Anniversaries.Count}.");
        return t.ToString();
    }
}

/// <summary>E-mail da analise (so administradores). Sem CPF: e-mail passa por servidores de terceiros.</summary>
public static class PortfolioAnalysisEmail
{
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static EmailMessage Build(IReadOnlyList<string> to, string brokerName, PortfolioAnalysis analysis, PortfolioMetricsDto m, string? appUrl)
    {
        var c = m.Current!;
        var p = m.Previous;
        var url = string.IsNullOrWhiteSpace(appUrl) ? null : appUrl.TrimEnd('/');
        var subject = $"Vitta · Análise da carteira de {PortfolioText.Month(c.Month)}" +
            (c.Commission is { } cm ? $" — comissão {PortfolioText.Money(cm)}" : $" — prêmio {PortfolioText.Money(c.Premium)}");
        var html = new StringBuilder();
        var text = new StringBuilder();
        html.Append("""<div style="font-family:Arial,Helvetica,sans-serif;color:#1f2937;max-width:660px;margin:0 auto">""");
        html.Append($"""<h2 style="color:#0f6e5c;margin:0 0 4px">Análise da carteira</h2><p style="margin:0 0 16px;color:#6b7280">{E(brokerName)} · {E(PortfolioText.Month(c.Month))}</p>""");
        text.AppendLine($"Análise da carteira — {brokerName} — {PortfolioText.Month(c.Month)}").AppendLine();

        // Comentario da IA primeiro: e o que o dono quer ler.
        if (analysis.Summary is { } summary)
        {
            foreach (var paragraph in summary.Split("\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                html.Append($"<p style=\"margin:0 0 10px;line-height:1.5\">{E(paragraph)}</p>");
            }

            text.AppendLine(summary).AppendLine();
            List("O que mudou", analysis.HighlightList, "#0f6e5c");
            List("Pontos de atenção", analysis.AttentionList, "#c2410c");
        }
        else
        {
            html.Append(Muted("O comentário da IA não ficou pronto desta vez. Os números abaixo foram calculados pela Vitta e estão corretos."));
            text.AppendLine("(Comentário da IA indisponível; números calculados pela Vitta.)").AppendLine();
        }

        // Numeros do sistema
        html.Append(Section("Números do mês"));
        html.Append("<table style=\"border-collapse:collapse;width:100%\">");
        text.AppendLine("NÚMEROS DO MÊS");
        if (c.Commission is { } commission)
        {
            Row("Comissão", PortfolioText.Money(commission), p?.Commission is { } pc ? PortfolioText.Variation(commission, pc) : null);
        }

        Row("Prêmio mensal", PortfolioText.Money(c.Premium), p is null ? null : PortfolioText.Variation(c.Premium, p.Premium));
        Row("Apólices", c.Policies.ToString(PortfolioText.PtBr), p is null ? null : PortfolioText.Variation(c.Policies, p.Policies, money: false));
        Row("Ticket médio", PortfolioText.Money(c.AverageTicket), p is null ? null : PortfolioText.Variation(c.AverageTicket, p.AverageTicket));
        Row("Entradas", c.Entered.ToString(PortfolioText.PtBr), null);
        Row("Saídas: perda real", c.LeftLoss.ToString(PortfolioText.PtBr), c.LostCommission > 0 ? PortfolioText.Money(c.LostCommission) : null);
        Row("Saídas: adiamento", c.LeftDeferred.ToString(PortfolioText.PtBr), c.DeferredCommission > 0 ? PortfolioText.Money(c.DeferredCommission) : null);
        Row("Saídas sem explicação", c.LeftUnexplained.ToString(PortfolioText.PtBr), c.UnexplainedCommission > 0 ? PortfolioText.Money(c.UnexplainedCommission) : null);
        html.Append("</table>");
        if (c.CarriedInsurers.Count > 0)
        {
            html.Append(Muted($"Sem importação neste mês (valem os números do mês anterior): {string.Join(", ", c.CarriedInsurers)}."));
        }

        if (m.NextMonth is { Returning: > 0 } n)
        {
            var line = $"{n.Returning} adiamento(s) devem voltar em {PortfolioText.Month(n.Month)}: receita esperada {PortfolioText.Money(n.Expected)}" +
                (n.Projected is { } proj ? $" (comissão projetada {PortfolioText.Money(proj)})" : "") + ".";
            html.Append($"<p style=\"background:#e8f0fb;color:#1e3a8a;border-radius:8px;padding:10px 12px;margin:12px 0\">{E(line)}</p>");
            text.AppendLine(line);
        }

        html.Append(Section("Evolução"));
        html.Append("<table style=\"border-collapse:collapse;width:100%;font-size:13px\"><tr style=\"color:#6b7280\"><td>Mês</td><td style=\"text-align:right\">Apólices</td><td style=\"text-align:right\">Prêmio</td><td style=\"text-align:right\">Comissão</td><td style=\"text-align:right\">Ticket</td></tr>");
        text.AppendLine().AppendLine("EVOLUÇÃO");
        foreach (var s in m.Series)
        {
            var monthCommission = s.Commission is { } x ? PortfolioText.Money(x) : "—";
            html.Append($"<tr><td>{E(PortfolioText.Month(s.Month))}</td><td style=\"text-align:right\">{s.Policies}</td><td style=\"text-align:right\">{E(PortfolioText.Money(s.Premium))}</td><td style=\"text-align:right\">{E(monthCommission)}</td><td style=\"text-align:right\">{E(PortfolioText.Money(s.AverageTicket))}</td></tr>");
            text.AppendLine($"{PortfolioText.Month(s.Month)}: {s.Policies} apólices, prêmio {PortfolioText.Money(s.Premium)}, comissão {monthCommission}");
        }

        html.Append("</table>");

        var value = m.RankedBy == "commission" ? "comissão" : "prêmio";
        Ranking($"5 clientes mais importantes (por {value})", m.TopClients);
        Ranking($"5 clientes menos importantes (por {value})", m.BottomClients);

        html.Append(Section("Concentração por seguradora"));
        text.AppendLine().AppendLine("CONCENTRAÇÃO POR SEGURADORA");
        foreach (var s in m.ByInsurer)
        {
            html.Append($"<p style=\"margin:4px 0\">{E(s.Label)}: <strong>{E(PortfolioText.Percent(s.Percent))}</strong> <span style=\"color:#6b7280\">({s.Policies} apólices)</span></p>");
            text.AppendLine($"{s.Label}: {PortfolioText.Percent(s.Percent)}");
        }

        if (m.Anniversaries.Count > 0)
        {
            html.Append(Muted($"{m.Anniversaries.Count} apólice(s) fazem aniversário nos próximos {PortfolioMetricsCalculator.AnniversaryDays} dias: bom momento para ligar."));
        }

        if (url is not null)
        {
            html.Append($"""<p style="margin:24px 0"><a href="{E(url)}/dashboard" style="background:#0f6e5c;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none">Abrir o Dashboard</a></p>""");
            text.AppendLine().AppendLine($"Abrir o Dashboard: {url}/dashboard");
        }

        html.Append("""<p style="color:#9ca3af;font-size:12px;margin-top:24px">Enviado só para os administradores da corretora. Os números são calculados pela Vitta; o comentário é escrito por IA e pode conter imprecisões. Desligue em Configurações → Notificações.</p></div>""");
        return new EmailMessage(to, subject, html.ToString(), text.ToString());

        void List(string title, IReadOnlyList<string> items, string color)
        {
            if (items.Count == 0)
            {
                return;
            }

            html.Append($"<h3 style=\"margin:16px 0 6px;font-size:14px;color:{color}\">{E(title)}</h3><ul style=\"padding-left:18px;margin:0\">");
            text.AppendLine(title.ToUpper(PortfolioText.PtBr));
            foreach (var item in items)
            {
                html.Append($"<li style=\"margin:0 0 4px\">{E(item)}</li>");
                text.AppendLine($"- {item}");
            }

            html.Append("</ul>");
            text.AppendLine();
        }

        void Row(string label, string current, string? note)
        {
            html.Append($"<tr><td style=\"padding:4px 0;color:#6b7280\">{E(label)}</td><td style=\"padding:4px 0;text-align:right\"><strong>{E(current)}</strong>{(note is null ? "" : $" <span style=\"color:#6b7280\">({E(note)})</span>")}</td></tr>");
            text.AppendLine($"{label}: {current}{(note is null ? "" : $" ({note})")}");
        }

        void Ranking(string title, IReadOnlyList<ClientRankDto> clients)
        {
            if (clients.Count == 0)
            {
                return;
            }

            html.Append(Section(title)).Append("<ol style=\"padding-left:20px;margin:0\">");
            text.AppendLine().AppendLine(title.ToUpper(PortfolioText.PtBr));
            foreach (var x in clients)
            {
                html.Append($"<li style=\"margin:0 0 4px\">{E(x.Name)} · {E(PortfolioText.Money(x.Value))} <span style=\"color:#6b7280\">({x.Policies} apólice(s))</span></li>");
                text.AppendLine($"- {x.Name} · {PortfolioText.Money(x.Value)}");
            }

            html.Append("</ol>");
        }
    }

    private static string Section(string title) => $"""<h3 style="margin:22px 0 8px;font-size:15px;border-bottom:1px solid #e5e7eb;padding-bottom:4px">{E(title)}</h3>""";
    private static string Muted(string value) => $"""<p style="color:#6b7280;margin:6px 0">{E(value)}</p>""";
    private static string E(string value) => Html.Encode(value);
}
