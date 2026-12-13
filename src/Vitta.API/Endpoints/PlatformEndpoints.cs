using Mediator;
using Microsoft.AspNetCore.Mvc;
using Vitta.API.Infrastructure;
using Vitta.Application.Features.Imports;
using Vitta.Application.Features.Insurers;
using Vitta.Application.Features.Platform;
using Vitta.Domain.Imports;
using Vitta.Domain.Settings;
using Vitta.Domain.Tenants;

namespace Vitta.API.Endpoints;

/// <summary>Area da Vitta (superadmin): corretoras, IA, e-mail, redes, modelos, seguradoras, saude, equipe, comunicados.</summary>
internal static class PlatformEndpoints
{
    public sealed record TenantInput(string Name, string Slug, string AdminName, string AdminEmail, string AdminPassword, TenantStatus? Status = null, string? BrandColor = null, Domain.Platform.PlanTier? Plan = null);
    public sealed record TenantPlanInput(Domain.Platform.PlanTier Tier, Domain.Platform.BillingCycle Cycle, DateTimeOffset? TrialEndsAt, decimal? Founder, DateOnly? FounderUntil, bool? ApplyModules);
    public sealed record BrandInput(string Color);
    public sealed record ProposalInput(Domain.Platform.ProposalLead Lead, Domain.Platform.ProposalTerms Terms, DateOnly? ValidUntil);
    public sealed record SendInput(bool Email);
    public sealed record DeclineInput(string? Reason);
    public sealed record SimulateInput(Domain.Platform.InvoiceStatus Status);
    public sealed record StartBillingInput(Domain.Platform.PaymentMethod Method, string TaxId, decimal? SetupFee, DateOnly? FirstDueDate);
    public sealed record CancelBillingInput(string? Reason);
    public sealed record AcceptTermsInput(bool AcceptTerms);
    public sealed record SignupInput(
        string BrokerName, string AdminName, string Email, string? Phone, string Password, int ActivePolicies, int Users, bool AcceptTerms, string? Website);
    public sealed record CancelAccountInput(string? Reason, string ConfirmName);

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
    private static string? UserAgent(HttpContext http) => http.Request.Headers.UserAgent.FirstOrDefault();
    public sealed record TenantUpdateInput(string Name, string Slug, TenantStatus Status, string? Domain, Guid? PrimaryAdminUserId, IReadOnlyList<TenantModule>? Modules);
    public sealed record PasswordInput(string TemporaryPassword);
    public sealed record SupportInput(string Reason);
    public sealed record AiInput(AiProvider? Provider, string? Model, string? Effort);
    public sealed record AiTestInput(AiProvider Provider, string Model, string Effort);
    public sealed record EmailInput(string? FromName);
    public sealed record EmailTestInput(string To);
    public sealed record SocialInput(bool? Simulated, string? MetaAppMode, string? Notes);
    public sealed record InviteInput(string Name, string Email, string TemporaryPassword);
    public sealed record AnnouncementInput(string Title, string Body, bool ShowInApp, DateTimeOffset? ShowUntil, bool SendEmail);
    public sealed record InsurerInput(string Name, bool IsActive);
    public sealed record LibraryInput(
        string Name, ImportTemplateKind Kind, Guid? InsurerId, string? SheetName, int HeaderRow, IReadOnlyList<ColumnMapping>? Columns, string? Notes);

    public static void MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/platform").WithTags("Area da Vitta").RequireAuthorization(AuthPolicies.SuperAdmin);

        p.MapGet("/dashboard", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlatformDashboardQuery(), ct)));
        p.MapGet("/health", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlatformHealthQuery(), ct)));
        p.MapGet("/usage", async (DateOnly? month, ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetUsageReportQuery(month), ct)));
        p.MapGet("/audit", async (Guid? tenantId, ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetAuditLogQuery(tenantId), ct)));

        // ---- Corretoras ----
        p.MapGet("/plans", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlanCatalogQuery(), ct)));
        p.MapPut("/plans", async (Domain.Platform.PlanCatalog i, ISender s, CancellationToken ct) => (await s.Send(new SavePlanCatalogCommand(i), ct)).ToNoContent());

        var pr = p.MapGroup("/proposals");
        pr.MapGet("/", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetProposalsQuery(), ct)));
        pr.MapPost("/suggest", async (Domain.Platform.ProposalLead lead, ISender s, CancellationToken ct) => Results.Ok(await s.Send(new SuggestProposalQuery(lead), ct)));
        pr.MapPost("/", async (ProposalInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveProposalCommand(null, i.Lead, i.Terms, i.ValidUntil), ct)).ToCreated("/api/platform/proposals"));
        pr.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new GetProposalQuery(id), ct)).ToOk());
        pr.MapPut("/{id:guid}", async (Guid id, ProposalInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveProposalCommand(id, i.Lead, i.Terms, i.ValidUntil), ct)).ToNoContent());
        pr.MapPost("/{id:guid}/send", async (Guid id, SendInput i, ISender s, CancellationToken ct) => (await s.Send(new SendProposalCommand(id, i.Email), ct)).ToOk());
        pr.MapPost("/{id:guid}/accept", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new AcceptProposalCommand(id, null, false), ct)).ToOk());
        pr.MapPost("/{id:guid}/decline", async (Guid id, DeclineInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new DeclineProposalCommand(id, null, i.Reason), ct)).ToNoContent());
        pr.MapGet("/{id:guid}/pdf", async (Guid id, ISender s, CancellationToken ct) =>
            await s.Send(new GetProposalPdfQuery(id, null), ct) is { } pdf ? Results.File(pdf.Data, "application/pdf", pdf.FileName) : Results.NotFound());

        // Financeiro (#19): receita, inadimplentes, cancelamentos, regras e nota fiscal.
        p.MapGet("/finance", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetFinanceQuery(), ct)));
        p.MapPut("/finance/settings", async (Domain.Platform.BillingSettings settings, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveBillingSettingsCommand(settings), ct)).ToNoContent());
        p.MapPost("/finance/invoices/{id:guid}/simulate", async (Guid id, SimulateInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SimulateInvoiceCommand(id, i.Status), ct)).ToNoContent());

        var t = p.MapGroup("/tenants");
        t.MapPost("/{id:guid}/reactivate", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new ReactivateTenantCommand(id), ct)).ToNoContent());
        t.MapGet("/{id:guid}/billing", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new GetBillingQuery(id), ct)).ToOk());
        t.MapPost("/{id:guid}/billing/start", async (Guid id, StartBillingInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new StartSubscriptionCommand(id, i.Method, i.TaxId, i.SetupFee, i.FirstDueDate), ct)).ToOk());
        t.MapPost("/{id:guid}/billing/cancel", async (Guid id, CancelBillingInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new CancelSubscriptionCommand(id, i.Reason), ct)).ToNoContent());
        t.MapGet("/", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetTenantsQuery(), ct)));
        t.MapPost("/", async (TenantInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new CreateTenantCommand(i.Name, i.Slug, i.AdminName, i.AdminEmail, i.AdminPassword, i.Status, i.BrandColor, i.Plan), ct)).ToCreated("/api/platform/tenants"));
        t.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new GetTenantDetailQuery(id), ct)).ToOk());
        t.MapPut("/{id:guid}", async (Guid id, TenantUpdateInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdateTenantCommand(id, i.Name, i.Slug, i.Status, i.Domain, i.PrimaryAdminUserId, i.Modules), ct)).ToNoContent());
        t.MapPost("/{id:guid}/activate", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantActiveCommand(id, true), ct)).ToNoContent());
        t.MapPost("/{id:guid}/deactivate", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantActiveCommand(id, false), ct)).ToNoContent());
        t.MapPut("/{id:guid}/ai", async (Guid id, AiInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantAiCommand(id, i.Provider, i.Model, i.Effort), ct)).ToNoContent());
        t.MapPost("/{id:guid}/users/{userId:guid}/reset-password", async (Guid id, Guid userId, PasswordInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new ResetTenantUserPasswordCommand(id, userId, i.TemporaryPassword), ct)).ToNoContent());
        t.MapPost("/{id:guid}/users/{userId:guid}/activate", async (Guid id, Guid userId, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantUserActiveCommand(id, userId, true), ct)).ToNoContent());
        t.MapPost("/{id:guid}/users/{userId:guid}/deactivate", async (Guid id, Guid userId, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantUserActiveCommand(id, userId, false), ct)).ToNoContent());
        t.MapGet("/{id:guid}/plan", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new GetTenantPlanQuery(id), ct)).ToOk());
        t.MapPut("/{id:guid}/plan", async (Guid id, TenantPlanInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdateTenantPlanCommand(id, i.Tier, i.Cycle, i.TrialEndsAt, i.Founder, i.FounderUntil, i.ApplyModules ?? true), ct)).ToNoContent());
        t.MapPut("/{id:guid}/brand", async (Guid id, BrandInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new Application.Features.Settings.SetTenantBrandCommand(id, i.Color), ct)).ToNoContent());
        t.MapPut("/{id:guid}/logo", async (Guid id, IFormFile file, ISender s, CancellationToken ct) =>
        {
            if (file is null || file.Length is 0 or > Domain.Settings.SiteImage.MaxBytes)
            {
                return Results.Problem(title: "Site.ImageSize", detail: "Imagem muito grande (máximo 1,5 MB).", statusCode: 400);
            }

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            return (await s.Send(new Application.Features.Settings.SetTenantLogoCommand(id, ms.ToArray()), ct)).ToNoContent();
        }).DisableAntiforgery();
        t.MapDelete("/{id:guid}/logo", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new Application.Features.Settings.SetTenantLogoCommand(id, null), ct)).ToNoContent());
        t.MapGet("/{id:guid}/logo", async (Guid id, ISender s, CancellationToken ct) =>
            await s.Send(new Application.Features.Settings.GetTenantLogoQuery(id), ct) is { } image
                ? Results.File(image.Data, image.ContentType) : Results.NotFound());
        t.MapPost("/{id:guid}/support", async (Guid id, SupportInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new EnterSupportCommand(id, i.Reason), ct)).ToOk());

        // ---- IA ----
        p.MapGet("/ai", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlatformAiQuery(), ct)));
        p.MapPut("/ai", async (AiInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdatePlatformAiCommand(i.Provider, i.Model, i.Effort), ct)).ToNoContent());
        p.MapPost("/ai/test", async (AiTestInput i, ISender s, CancellationToken ct) =>
            Results.Ok(await s.Send(new TestAiConnectionCommand(i.Provider, i.Model, i.Effort), ct)));

        // ---- E-mail ----
        p.MapGet("/email", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlatformEmailQuery(), ct)));
        p.MapPut("/email", async (EmailInput i, ISender s, CancellationToken ct) => (await s.Send(new UpdatePlatformEmailCommand(i.FromName), ct)).ToNoContent());
        p.MapPost("/email/test", async (EmailTestInput i, ISender s, CancellationToken ct) => (await s.Send(new SendTestEmailCommand(i.To), ct)).ToNoContent());

        // ---- Redes ----
        p.MapGet("/social", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPlatformSocialQuery(), ct)));
        p.MapPut("/social", async (SocialInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdatePlatformSocialCommand(i.Simulated, i.MetaAppMode, i.Notes), ct)).ToNoContent());

        // ---- Equipe Vitta ----
        p.MapGet("/team", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetTeamQuery(), ct)));
        p.MapPost("/team", async (InviteInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new InviteTeamMemberCommand(i.Name, i.Email, i.TemporaryPassword), ct)).ToCreated("/api/platform/team"));
        p.MapPost("/team/{id:guid}/activate", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new SetTeamMemberActiveCommand(id, true), ct)).ToNoContent());
        p.MapPost("/team/{id:guid}/deactivate", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new SetTeamMemberActiveCommand(id, false), ct)).ToNoContent());
        p.MapPost("/team/{id:guid}/reset-password", async (Guid id, PasswordInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new ResetTeamMemberPasswordCommand(id, i.TemporaryPassword), ct)).ToNoContent());

        // ---- Comunicados ----
        p.MapGet("/announcements", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetAnnouncementsQuery(), ct)));
        p.MapPost("/announcements", async (AnnouncementInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new CreateAnnouncementCommand(i.Title, i.Body, i.ShowInApp, i.ShowUntil, i.SendEmail), ct)).ToOk());
        p.MapPost("/announcements/{id:guid}/hide", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new HideAnnouncementCommand(id), ct)).ToNoContent());

        // ---- Seguradoras ----
        p.MapGet("/insurers", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetInsurersQuery(IncludeInactive: true), ct)));
        p.MapPut("/insurers/{id:guid}", async (Guid id, InsurerInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new UpdateInsurerCommand(id, i.Name, i.IsActive), ct)).ToNoContent());
        p.MapPut("/insurers/{id:guid}/logo", async (Guid id, IFormFile file, ISender s, CancellationToken ct) =>
        {
            if (file is null || file.Length is 0 or > Domain.Insurers.Insurer.MaxLogoBytes)
            {
                return Results.Problem(title: "Insurer.InvalidLogo", detail: "Logo em PNG, JPG, WebP ou SVG com até 300 KB.", statusCode: 400);
            }

            await using var ms = await Uploads.ToMemoryAsync(file, ct);
            return (await s.Send(new SetInsurerLogoCommand(id, ms.ToArray(), file.ContentType), ct)).ToNoContent();
        }).DisableAntiforgery();
        p.MapDelete("/insurers/{id:guid}/logo", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new SetInsurerLogoCommand(id, null, null), ct)).ToNoContent());

        // ---- Biblioteca de modelos de planilha ----
        var l = p.MapGroup("/templates");
        l.MapGet("/", async (ImportTemplateKind? kind, ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetLibraryTemplatesQuery(kind), ct)));
        l.MapGet("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new GetLibraryTemplateQuery(id), ct)).ToOk());
        l.MapPost("/", async (LibraryInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveLibraryTemplateCommand(null, i.Name, i.Kind, i.InsurerId, i.SheetName, i.HeaderRow, i.Columns ?? [], i.Notes), ct))
                .ToCreated("/api/platform/templates"));
        l.MapPut("/{id:guid}", async (Guid id, LibraryInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveLibraryTemplateCommand(id, i.Name, i.Kind, i.InsurerId, i.SheetName, i.HeaderRow, i.Columns ?? [], i.Notes), ct)).ToNoContent());
        l.MapPost("/{id:guid}/activate", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new SetLibraryTemplateActiveCommand(id, true), ct)).ToNoContent());
        l.MapPost("/{id:guid}/deactivate", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new SetLibraryTemplateActiveCommand(id, false), ct)).ToNoContent());
        l.MapDelete("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) => (await s.Send(new DeleteLibraryTemplateCommand(id), ct)).ToNoContent());
        l.MapGet("/fields", async (ImportTemplateKind kind, ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetImportFieldsQuery(kind), ct)));
        l.MapPost("/analyze", async ([FromForm] ImportTemplateKind kind, [FromForm] string? sheetName, IFormFile file, ISender s, CancellationToken ct) =>
        {
            if (Uploads.Check(file) is { } problem)
            {
                return problem;
            }

            await using var stream = await Uploads.ToMemoryAsync(file, ct);
            return (await s.Send(new AnalyzeSpreadsheetCommand(kind, file.FileName, stream, sheetName, Platform: true), ct)).ToOk();
        }).DisableAntiforgery();
    }

    /// <summary>Sem politica de superadmin: saida do suporte (token de suporte), avisos para as corretoras e logo publico.</summary>
    public static void MapPlatformSharedEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/support/exit", async (ISender s, CancellationToken ct) => (await s.Send(new ExitSupportCommand(), ct)).ToNoContent())
            .WithTags("Area da Vitta").RequireAuthorization();
        app.MapGet("/announcements", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetVisibleAnnouncementsQuery(), ct)))
            .WithTags("Area da Vitta").RequireAuthorization(AuthPolicies.TenantMember);
        // Proposta publica (#21): link aleatorio, sem login e sem corretora.
        var pub = app.MapGroup("/public/proposals").WithTags("Publico").AllowAnonymous();
        pub.MapGet("/{token}", async (string token, bool? preview, ISender s, CancellationToken ct) =>
            await s.Send(new GetPublicProposalQuery(token, preview ?? false), ct) is { } p ? Results.Ok(p) : Results.NotFound());
        pub.MapGet("/{token}/pdf", async (string token, ISender s, CancellationToken ct) =>
            await s.Send(new GetProposalPdfQuery(null, token), ct) is { } pdf ? Results.File(pdf.Data, "application/pdf", pdf.FileName) : Results.NotFound());
        pub.MapPost("/{token}/accept", async (string token, AcceptTermsInput? i, HttpContext http, ISender s, CancellationToken ct) =>
            (await s.Send(new AcceptProposalCommand(null, token, true, i?.AcceptTerms == true, Ip(http), UserAgent(http)), ct)).ToOk())
            .RequireRateLimiting(PublicEndpoints.RateLimitPolicy);

        // Pronto para vender (#20): precos e cadastro pelo site (sem login, com limite por IP).
        var site = app.MapGroup("/public").WithTags("Publico").AllowAnonymous();
        site.MapGet("/plans", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetPublicPlansQuery(), ct)));
        site.MapPost("/signup", async (SignupInput i, HttpContext http, ISender s, CancellationToken ct) =>
            (await s.Send(new SignupCommand(i.BrokerName, i.AdminName, i.Email, i.Phone, i.Password, i.ActivePolicies, i.Users, i.AcceptTerms, i.Website,
                Ip(http), UserAgent(http)), ct)).ToOk()).RequireRateLimiting(PublicEndpoints.RateLimitPolicy);

        // Termos (LGPD) e conta da corretora: fora do filtro de so leitura (cancelada ainda exporta e aceita os termos).
        app.MapGet("/legal/status", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new GetLegalStatusQuery(), ct)))
            .WithTags("Configuracoes").RequireAuthorization(AuthPolicies.TenantMember);
        app.MapPost("/legal/accept", async (HttpContext http, ISender s, CancellationToken ct) =>
            (await s.Send(new AcceptLegalCommand(Ip(http), UserAgent(http)), ct)).ToNoContent()).WithTags("Configuracoes").RequireAuthorization(AuthPolicies.Admin);
        app.MapGet("/account/export", async (ISender s, CancellationToken ct) =>
            await s.Send(new ExportAccountQuery(), ct) is { IsSuccess: true } r ? Results.File(r.Value.Data, "application/zip", r.Value.FileName) : Results.NotFound())
            .WithTags("Configuracoes").RequireAuthorization(AuthPolicies.Admin);
        app.MapPost("/account/cancel", async (CancelAccountInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new CancelAccountCommand(i.Reason, i.ConfirmName), ct)).ToNoContent()).WithTags("Configuracoes").RequireAuthorization(AuthPolicies.Admin);
        pub.MapPost("/{token}/decline", async (string token, DeclineInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new DeclineProposalCommand(null, token, i.Reason), ct)).ToNoContent()).RequireRateLimiting(PublicEndpoints.RateLimitPolicy);

        // Meu plano (#18): plano, uso, limites e precos para a corretora.
        app.MapGet("/my-plan", async (ISender s, CancellationToken ct) => (await s.Send(new GetMyPlanQuery(), ct)).ToOk())
            .WithTags("Configuracoes").RequireAuthorization(AuthPolicies.Admin);

        // Assinatura e faturas (#19) em Meu plano. Fica fora do filtro de so leitura: e por aqui que a corretora regulariza.
        var billing = app.MapGroup("/my-plan/billing").WithTags("Configuracoes");
        billing.MapGet("/", async (ISender s, CancellationToken ct) => (await s.Send(new GetBillingQuery(null), ct)).ToOk())
            .RequireAuthorization(AuthPolicies.TenantMember);
        billing.MapPost("/start", async (StartBillingInput i, ISender s, CancellationToken ct) =>
            (await s.Send(new StartSubscriptionCommand(null, i.Method, i.TaxId), ct)).ToOk()).RequireAuthorization(AuthPolicies.Admin);

        // Webhook do gateway (Asaas): sem login, protegido pelo token do cabecalho asaas-access-token.
        app.MapPost("/billing/webhook", async (HttpContext http, IBillingWebhookReader reader, ISender s, CancellationToken ct) =>
        {
            if (!reader.Configured)
            {
                return Results.NotFound();
            }

            if (!reader.Authorized(http.Request.Headers["asaas-access-token"].FirstOrDefault()))
            {
                return Results.Unauthorized();
            }

            using var body = new StreamReader(http.Request.Body);
            var e = reader.Read(await body.ReadToEndAsync(ct));
            if (e is null)
            {
                return Results.BadRequest();
            }

            var handled = await s.Send(new HandleBillingEventCommand(e), ct);
            return handled.IsSuccess ? Results.Ok() : handled.ToProblem();
        }).AllowAnonymous().WithTags("Publico");

        // Marca da corretora (#23): todo usuario ve a cor e o logo no topo do menu.
        app.MapGet("/brand", async (ISender s, CancellationToken ct) => Results.Ok(await s.Send(new Application.Features.Settings.GetBrandQuery(), ct)))
            .WithTags("Configuracoes").RequireAuthorization(AuthPolicies.TenantMember);
        app.MapGet("/brand/logo", async (HttpContext http, ISender s, CancellationToken ct) =>
        {
            if (await s.Send(new Application.Features.Site.GetSiteImageQuery("logo"), ct) is not { } image)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(image.Data, image.ContentType);
        }).WithTags("Configuracoes").RequireAuthorization(AuthPolicies.TenantMember);
        app.MapGet("/public/insurers/{id:guid}/logo", async (Guid id, HttpContext http, ISender s, CancellationToken ct) =>
        {
            if (await s.Send(new GetInsurerLogoQuery(id), ct) is not { } logo)
            {
                return Results.NotFound();
            }

            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(logo.Data, logo.ContentType);
        }).WithTags("Publico").AllowAnonymous();
    }
}
