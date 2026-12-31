using System.Text.Encodings.Web;
using Vitta.Application.Features.Notifications;

namespace Vitta.API.Infrastructure;

/// <summary>Pagina do link "Nao quero mais receber mensagens" dos e-mails aos clientes (#17).</summary>
internal static class UnsubscribePage
{
    public static string Render(UnsubscribeDto d)
    {
        static string H(string s) => HtmlEncoder.Default.Encode(s);
        var body = d.Done
            ? $"<h1>Pronto</h1><p>Você não vai mais receber mensagens da {H(d.BrokerName)}. Se mudar de ideia, fale com a corretora.</p>"
            : $"<h1>Parar de receber mensagens?</h1><p>A {H(d.BrokerName)} não vai mais mandar mensagens de aniversário, festas e novidades para você.</p>"
              + "<form method=\"post\"><button type=\"submit\">Não quero mais receber</button></form>";
        return $$"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <title>{{H(d.BrokerName)}}</title>
            <style>
            body { margin: 0; background: #f2f5f4; color: #16211e; font: 19px/1.55 system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif; }
            main { max-width: 480px; margin: 8vh auto; background: #fff; padding: 28px; border-radius: 12px; }
            h1 { font-size: 1.5rem; line-height: 1.25; margin: 0 0 12px; }
            button { width: 100%; min-height: 48px; border: 0; border-radius: 10px; background: #16211e; color: #fff; font: inherit; font-weight: 600; cursor: pointer; }
            </style>
            </head>
            <body><main style="border-top: 6px solid {{H(d.AccentColor)}}">{{body}}</main></body>
            </html>
            """;
    }
}
