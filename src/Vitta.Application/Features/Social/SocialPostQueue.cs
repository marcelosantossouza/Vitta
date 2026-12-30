using System.Buffers.Text;
using Mediator;
using Vitta.Application.Abstractions.Auth;
using Vitta.Application.Abstractions.Persistence;
using Vitta.Application.Abstractions.Social;
using Vitta.Application.Abstractions.Tenancy;
using Vitta.Application.Common;
using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Contacts;
using Vitta.Domain.Social;

namespace Vitta.Application.Features.Social;

// Fila de envio de um post para os clientes (#33): o Vitta abre a conversa de cada um (wa.me, pelo telefone do cadastro) com o
// texto pronto; o corretor toca em enviar e confirma. Sem API paga e sem robo.

public sealed record QueueClient(Guid Id, string FullName, string? Phone, bool AcceptsMessages, bool HasActivePolicy);

public interface ISocialDeliveryRepository
{
    /// <summary>Todos os clientes da corretora (projecao leve).</summary>
    Task<IReadOnlyList<QueueClient>> ClientsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SocialPostDelivery>> ListAsync(Guid postId, CancellationToken ct = default);
    Task<SocialPostDelivery?> GetAsync(Guid postId, Guid clientId, CancellationToken ct = default);
    /// <summary>Envios feitos pelo usuario desde o instante (o limite do dia e do numero de cada um).</summary>
    Task<int> CountSentAsync(Guid? userId, DateTimeOffset since, CancellationToken ct = default);
    void Add(SocialPostDelivery delivery);
    void Remove(SocialPostDelivery delivery);
    /// <summary>Zera a fila do post (reabrir).</summary>
    Task ClearAsync(Guid postId, CancellationToken ct = default);
}

/// <param name="Phone">Para wa.me (55 + DDD + numero).</param>
/// <param name="Greeting">Abertura com o nome do cliente (varia de um para outro).</param>
/// <param name="Status">Nulo = ainda nao enviado.</param>
public sealed record QueueClientDto(
    Guid ClientId, string Name, string Phone, string Greeting, bool HasActivePolicy, DeliveryStatus? Status, DateTimeOffset? At);

/// <param name="Body">Texto igual para todos (link, legenda e aviso), editavel antes de enviar.</param>
/// <param name="SentToday">Envios de hoje deste usuario, somando todos os posts.</param>
public sealed record PostQueueDto(
    string Body, string? Link, int SuggestedPerDay, int SentToday, IReadOnlyList<QueueClientDto> Clients,
    int WithoutPhone, int OptedOut, int SamePhone);

public static class PostQueue
{
    /// <summary>Sugestao de cautela (nao e regra publicada pelo WhatsApp): muitos envios iguais no dia podem bloquear o numero.</summary>
    public const int SuggestedPerDay = 30;

    private static readonly string[] Greetings =
    [
        "Oi, {nome}! Tudo bem? Aqui é da {corretora}.",
        "Olá, {nome}! Passando para compartilhar uma mensagem da {corretora} com você.",
        "Oi, {nome}! A {corretora} preparou isto para você:",
        "Olá, {nome}, como vai? Uma mensagem da {corretora} para você.",
    ];

    public static string Greeting(Guid clientId, int seed, string fullName, string broker) =>
        Birthdays.Fill(Greetings[Birthdays.Pick(clientId, seed, Greetings.Length)], Birthdays.FirstName(fullName), broker, null);

    /// <summary>O link vem antes da legenda: o WhatsApp monta a miniatura do primeiro link do texto.</summary>
    public static string Body(string caption, string? link) =>
        string.Join("\n\n", new[] { link, caption.Trim(), "Se preferir não receber mensagens assim, é só me avisar." }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>
    /// Quem entra na fila: um cliente por telefone (casal com o mesmo numero recebe uma vez). Se alguem daquele numero
    /// pediu para nao receber, o numero todo fica de fora.
    /// </summary>
    public static (IReadOnlyList<(QueueClient Client, string Phone)> Clients, int WithoutPhone, int OptedOut, int SamePhone) Select(
        IEnumerable<QueueClient> clients, IReadOnlySet<Guid> handled)
    {
        var all = clients.Select(c => (Client: c, Phone: WhatsAppPhone.ForLink(c.Phone))).ToList();
        var blocked = all.Where(x => !x.Client.AcceptsMessages && x.Phone is not null).Select(x => x.Phone!).ToHashSet();
        var optedOut = all.Count(x => !x.Client.AcceptsMessages || (x.Phone is not null && blocked.Contains(x.Phone)));
        var withoutPhone = all.Count(x => x.Client.AcceptsMessages && x.Phone is null);
        var eligible = all.Where(x => x.Client.AcceptsMessages && x.Phone is not null && !blocked.Contains(x.Phone)).ToList();
        var byName = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true);
        var chosen = eligible.GroupBy(x => x.Phone!)
            .Select(g => g.OrderByDescending(x => handled.Contains(x.Client.Id)).ThenByDescending(x => x.Client.HasActivePolicy)
                .ThenBy(x => x.Client.FullName, byName).ThenBy(x => x.Client.Id).First())
            .OrderBy(x => x.Client.FullName, byName).Select(x => (x.Client, x.Phone!)).ToList();
        return (chosen, withoutPhone, optedOut, eligible.Count - chosen.Count);
    }
}

public sealed record GetPostQueueQuery(Guid PostId) : IQuery<Result<PostQueueDto>>;

public sealed class GetPostQueueHandler(
    ISocialPostRepository posts, ISocialDeliveryRepository deliveries, SocialBrandService brands, SocialOptions options,
    ICurrentUser user, TimeProvider time) : IQueryHandler<GetPostQueueQuery, Result<PostQueueDto>>
{
    public async ValueTask<Result<PostQueueDto>> Handle(GetPostQueueQuery q, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(q.PostId, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        if (!post.CanShare)
        {
            return SocialErrors.NotApproved;
        }

        var broker = (await brands.GetAsync(ct)).Brand.Name;
        var done = (await deliveries.ListAsync(post.Id, ct)).ToDictionary(d => d.ClientId);
        var (clients, withoutPhone, optedOut, samePhone) = PostQueue.Select(await deliveries.ClientsAsync(ct), done.Keys.ToHashSet());
        var link = PublicPostLink.ForMessage(options.PublicBaseUrl, post);
        var midnight = AppClock.BrazilToUtc(time.Today(), TimeOnly.MinValue);
        return new PostQueueDto(PostQueue.Body(post.Caption, link), link, PostQueue.SuggestedPerDay,
            await deliveries.CountSentAsync(user.UserId, midnight, ct),
            clients.Select(x =>
            {
                var d = done.GetValueOrDefault(x.Client.Id);
                return new QueueClientDto(x.Client.Id, x.Client.FullName, x.Phone,
                    PostQueue.Greeting(x.Client.Id, post.ScheduledFor.DayOfYear, x.Client.FullName, broker), x.Client.HasActivePolicy, d?.Status, d?.At);
            }).ToList(),
            withoutPhone, optedOut, samePhone);
    }
}

/// <summary>O corretor confirmou o envio (ou pulou o cliente). Repetir a chamada nao duplica.</summary>
public sealed record MarkPostDeliveryCommand(Guid PostId, Guid ClientId, DeliveryStatus Status) : ICommand<Result>;

public sealed class MarkPostDeliveryHandler(
    ISocialPostRepository posts, IClientRepository clients, ISocialDeliveryRepository deliveries, IContactLogRepository logs,
    IUserRepository users, ICurrentUser user, TimeProvider time, IUnitOfWork uow) : ICommandHandler<MarkPostDeliveryCommand, Result>
{
    public async ValueTask<Result> Handle(MarkPostDeliveryCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.PostId, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        if (!post.CanShare)
        {
            return SocialErrors.NotApproved;
        }

        if (await clients.GetByIdAsync(c.ClientId, ct) is not { } client)
        {
            return ClientErrors.NotFound(c.ClientId);
        }

        if (!client.AcceptsMessages)
        {
            return Error.Conflict("WhatsApp.OptOut", "Este cliente pediu para não receber mensagens.");
        }

        var now = time.GetUtcNow();
        var sent = c.Status == DeliveryStatus.Sent;
        if (await deliveries.GetAsync(post.Id, client.Id, ct) is { } existing)
        {
            if (!sent || !existing.MarkSent(now, user.UserId))
            {
                return Result.Success(); // ja registrado
            }
        }
        else
        {
            deliveries.Add(SocialPostDelivery.Create(post.Id, client.Id, c.Status, now, user.UserId));
        }

        if (sent)
        {
            await PostDeliveryLog.AddAsync(logs, users, user, client.Id, now, $"Post \"{post.Headline}\" enviado pelo WhatsApp.", ct);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Volta o cliente para a fila (tocou errado ou nao enviou).</summary>
public sealed record UndoPostDeliveryCommand(Guid PostId, Guid ClientId) : ICommand<Result>;

public sealed class UndoPostDeliveryHandler(
    ISocialPostRepository posts, ISocialDeliveryRepository deliveries, IContactLogRepository logs, IUserRepository users,
    ICurrentUser user, TimeProvider time, IUnitOfWork uow) : ICommandHandler<UndoPostDeliveryCommand, Result>
{
    public async ValueTask<Result> Handle(UndoPostDeliveryCommand c, CancellationToken ct)
    {
        if (await posts.GetByIdAsync(c.PostId, ct) is not { } post)
        {
            return SocialErrors.PostNotFound;
        }

        if (await deliveries.GetAsync(post.Id, c.ClientId, ct) is not { } delivery)
        {
            return Result.Success();
        }

        deliveries.Remove(delivery);
        if (delivery.Status == DeliveryStatus.Sent)
        {
            await PostDeliveryLog.AddAsync(logs, users, user, c.ClientId, time.GetUtcNow(),
                $"Registro do envio do post \"{post.Headline}\" desfeito.", ct);
        }

        await uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal static class PostDeliveryLog
{
    public static async Task AddAsync(IContactLogRepository logs, IUserRepository users, ICurrentUser user, Guid clientId,
        DateTimeOffset now, string text, CancellationToken ct)
    {
        var name = user.UserId is { } uid ? (await users.GetByIdAsync(uid, ct))?.Name : null;
        var log = ContactLog.Create(null, clientId, now, ContactChannel.WhatsApp, text, user.UserId, name);
        if (log.IsSuccess)
        {
            logs.Add(log.Value);
        }
    }
}

// ---------- Pagina publica do post (o link da mensagem) ----------

/// <summary>Endereco curto do post: o id (aleatorio, nao da para adivinhar) em 22 caracteres.</summary>
public static class PublicPostLink
{
    public static string? For(string? baseUrl, Guid postId) =>
        string.IsNullOrWhiteSpace(baseUrl) ? null : $"{baseUrl.TrimEnd('/')}/api/public/p/{Code(postId)}";

    /// <summary>Muda quando o desenho da miniatura muda.</summary>
    public const int Design = 2;

    /// <summary>
    /// Link que vai na mensagem. O final muda com a arte: o WhatsApp guarda a miniatura de cada endereco e continuaria
    /// mostrando a antiga.
    /// </summary>
    public static string? ForMessage(string? baseUrl, SocialPost post) =>
        For(baseUrl, post.Id) is { } url ? $"{url}?a={Design}.{post.ArtVersion}" : null;

    public static string Code(Guid postId) => Base64Url.EncodeToString(postId.ToByteArray());

    public static Guid? Parse(string? code)
    {
        if (code is not { Length: 22 } || !Base64Url.IsValid(code))
        {
            return null;
        }

        var bytes = Base64Url.DecodeFromChars(code);
        return bytes.Length == 16 ? new Guid(bytes) : null;
    }
}

public sealed record PublicPostDto(
    string Headline, string? Subtitle, string Caption, string BrokerName, string Footer, string AccentColor, string? SiteUrl, string Url, int ArtVersion);

/// <summary>Post para quem recebeu o link. So aprovado/publicado; rascunho e descartado nao aparecem.</summary>
public sealed record GetPublicPostQuery(string Code) : IQuery<PublicPostDto?>;

public sealed class GetPublicPostHandler(ISocialPostRepository posts, SocialBrandService brands, ITenantContext tenant, SocialOptions options)
    : IQueryHandler<GetPublicPostQuery, PublicPostDto?>
{
    public async ValueTask<PublicPostDto?> Handle(GetPublicPostQuery q, CancellationToken ct)
    {
        if (PublicPostLink.Parse(q.Code) is not { } id || await posts.GetPublicAsync(id, ct) is not { } post)
        {
            return null;
        }

        tenant.Use(post.TenantId);
        var brand = (await brands.GetAsync(ct)).Brand;
        return new PublicPostDto(post.Headline, post.Subtitle, post.Caption, brand.Name, SocialText.SusepFooter(brand), brand.AccentColor,
            brand.SiteUrl, PublicPostLink.For(options.PublicBaseUrl, post.Id) ?? string.Empty, post.ArtVersion);
    }
}

/// <summary>Miniatura do link em JPEG leve (o WhatsApp nao mostra imagem pesada), montada na hora: segue o desenho e a marca atuais.</summary>
public sealed record GetPublicPostImageQuery(string Code) : IQuery<byte[]?>;

public sealed class GetPublicPostImageHandler(
    ISocialPostRepository posts, IPostArtRenderer renderer, SocialArtService art, SocialBrandService brands, ITenantContext tenant)
    : IQueryHandler<GetPublicPostImageQuery, byte[]?>
{
    public async ValueTask<byte[]?> Handle(GetPublicPostImageQuery q, CancellationToken ct)
    {
        if (PublicPostLink.Parse(q.Code) is not { } id || await posts.GetPublicAsync(id, ct) is not { } post)
        {
            return null;
        }

        tenant.Use(post.TenantId);
        return renderer.ToJpeg(await art.RenderAsync(post, await brands.GetAsync(ct), PostArtVariant.Link, ct), 1200);
    }
}
