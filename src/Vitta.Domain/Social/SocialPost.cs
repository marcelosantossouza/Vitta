using Vitta.Domain.Common;

namespace Vitta.Domain.Social;

/// <summary>Conteudo editavel de um post (da IA ou do corretor).</summary>
public sealed record SocialPostContent(
    SocialTopicKind TopicKind,
    string TopicLabel,
    Guid? InsurerId,
    string Headline,
    string? Subtitle,
    string Caption,
    string? GoogleSummary,
    IReadOnlyList<string>? Hashtags);

/// <summary>
/// Um post do calendario. Nasce rascunho e so e publicado depois de aprovado. Cada rede escolhida vira um
/// <see cref="SocialPostTarget"/>, publicado (e retentado) de forma independente.
/// </summary>
public sealed class SocialPost : AggregateRoot, ITenantOwned
{
    public Guid TenantId { get; private set; }

    /// <summary>Tentativas por rede: a primeira + 3 novas (5 min, 30 min, 2 h).</summary>
    public const int MaxAttempts = 4;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2)];

    /// <summary>Publicacao "presa" ha mais que isto (API caiu no meio) nao e repetida: pode ja ter saido.</summary>
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    private readonly List<SocialPostTarget> _targets = [];

    private SocialPost() { } // EF

    public DateTimeOffset ScheduledFor { get; private set; }
    public SocialTopicKind TopicKind { get; private set; }
    public string TopicLabel { get; private set; } = null!;
    public Guid? InsurerId { get; private set; }
    public string Headline { get; private set; } = null!;
    public string? Subtitle { get; private set; }
    public string Caption { get; private set; } = null!;
    public string? GoogleSummary { get; private set; }
    public string HashtagsText { get; private set; } = string.Empty;
    /// <summary>Avisos da IA e do lint, um por linha.</summary>
    public string? ComplianceNotes { get; private set; }
    /// <summary>"anthropic/claude-haiku-5-5" quando veio da IA; nulo = escrito a mao.</summary>
    public string? GeneratedBy { get; private set; }
    public SocialPostStatus Status { get; private set; }
    public Guid? ApprovedByUserId { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    /// <summary>Muda quando titulo/subtitulo/foto mudam: a arte precisa ser refeita.</summary>
    public int ArtVersion { get; private set; } = 1;
    /// <summary>Busca de foto sugerida pela IA (em ingles, ex.: "family picnic park"). Usada nas sugestoes do editor.</summary>
    public string? PhotoQuery { get; private set; }
    /// <summary>Foto do banco usada na arte (ex.: "pexels:12345"); nula = arte so com a cor da marca. Os bytes ficam em <see cref="SocialPostPhoto"/>.</summary>
    public string? PhotoRef { get; private set; }
    /// <summary>Nome do fotografo (credito mostrado no editor).</summary>
    public string? PhotoCredit { get; private set; }
    /// <summary>Pagina da foto no banco de imagens.</summary>
    public string? PhotoPageUrl { get; private set; }
    public bool HasPhoto => PhotoRef is not null;

    public IReadOnlyCollection<SocialPostTarget> Targets => _targets.AsReadOnly();
    public IReadOnlyList<string> Hashtags => HashtagsText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    public IReadOnlyList<SocialChannel> Channels => _targets.Select(t => t.Channel).Order().ToList();
    public IReadOnlyList<string> ComplianceWarnings => (ComplianceNotes ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public bool IsEditable => Status is SocialPostStatus.Draft or SocialPostStatus.Approved or SocialPostStatus.Expired;

    public static Result<SocialPost> Create(
        SocialPostContent content, DateTimeOffset scheduledFor, IEnumerable<SocialChannel> channels,
        string? generatedBy = null, IEnumerable<string>? aiNotes = null)
    {
        var post = new SocialPost { Status = SocialPostStatus.Draft, GeneratedBy = SocialText.Clean(generatedBy, 100) };
        var result = post.Apply(content, scheduledFor, channels, aiNotes);
        return result.IsFailure ? result.Error : post;
    }

    /// <summary>Editar um post aprovado volta para rascunho: precisa ser aprovado de novo.</summary>
    public Result Edit(SocialPostContent content, DateTimeOffset scheduledFor, IEnumerable<SocialChannel> channels)
    {
        if (!IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        var result = Apply(content, scheduledFor, channels, aiNotes: null);
        if (result.IsSuccess)
        {
            Status = SocialPostStatus.Draft;
            ApprovedAt = null;
            ApprovedByUserId = null;
        }

        return result;
    }

    /// <summary>Texto refeito pela IA (mantem data, canais e assunto).</summary>
    public Result Rewrite(string headline, string? subtitle, string caption, string? googleSummary, IReadOnlyList<string>? hashtags,
        string generatedBy, IEnumerable<string>? aiNotes)
    {
        var content = new SocialPostContent(TopicKind, TopicLabel, InsurerId, headline, subtitle, caption, googleSummary, hashtags);
        var result = Edit(content, ScheduledFor, Channels);
        if (result.IsSuccess)
        {
            GeneratedBy = SocialText.Clean(generatedBy, 100);
            SetNotes(aiNotes);
        }

        return result;
    }

    private Result Apply(SocialPostContent c, DateTimeOffset scheduledFor, IEnumerable<SocialChannel> channels, IEnumerable<string>? aiNotes)
    {
        var headline = SocialText.Clean(c.Headline, SocialText.HeadlineMax);
        if (headline is null)
        {
            return SocialErrors.HeadlineRequired;
        }

        var caption = SocialText.Clean(c.Caption, SocialText.CaptionMax, multiline: true);
        if (caption is null)
        {
            return SocialErrors.CaptionRequired;
        }

        var topic = SocialText.Clean(c.TopicLabel, 120);
        if (topic is null || !Enum.IsDefined(c.TopicKind))
        {
            return SocialErrors.TopicRequired;
        }

        var list = (channels ?? []).Where(Enum.IsDefined).Distinct().ToList();
        if (list.Count == 0)
        {
            return SocialErrors.ChannelsRequired;
        }

        // Avisos que vieram da IA (o lint local e recalculado com o texto novo).
        var previousAiNotes = aiNotes ?? (GeneratedBy is null || Headline is null ? null : AiNotes().ToList());
        var subtitle = SocialText.Clean(c.Subtitle, SocialText.SubtitleMax);
        if (headline != Headline || subtitle != Subtitle)
        {
            ArtVersion = Headline is null ? 1 : ArtVersion + 1;
        }

        TopicKind = c.TopicKind;
        TopicLabel = topic;
        InsurerId = c.TopicKind == SocialTopicKind.Insurer ? c.InsurerId : null;
        Headline = headline;
        Subtitle = subtitle;
        Caption = caption;
        GoogleSummary = SocialText.Clean(c.GoogleSummary, SocialText.GoogleSummaryMax, multiline: true);
        HashtagsText = string.Join(' ', SocialText.NormalizeHashtags(c.Hashtags).Take(SocialSettings.MaxHashtags));
        ScheduledFor = scheduledFor.ToUniversalTime();
        _targets.RemoveAll(t => !list.Contains(t.Channel));
        foreach (var channel in list.Where(ch => _targets.All(t => t.Channel != ch)))
        {
            _targets.Add(new SocialPostTarget(channel));
        }

        foreach (var target in _targets)
        {
            target.Reset();
        }

        SetNotes(previousAiNotes);
        Touch();
        return Result.Success();
    }

    /// <summary>Avisos vindos da IA que nao sao do lint local (o lint e recalculado a cada edicao).</summary>
    private IEnumerable<string> AiNotes()
    {
        var lint = SocialText.ComplianceWarnings(Headline, Subtitle, Caption, GoogleSummary).ToHashSet();
        return ComplianceWarnings.Where(w => !lint.Contains(w));
    }

    private void SetNotes(IEnumerable<string>? aiNotes)
    {
        var notes = (aiNotes ?? []).Select(n => n.Trim().ReplaceLineEndings(" ")).Where(n => n.Length > 0)
            .Concat(SocialText.ComplianceWarnings(Headline, Subtitle, Caption, GoogleSummary))
            .Distinct().Take(10).Select(n => n.Length > 300 ? n[..300] : n);
        ComplianceNotes = SocialText.Clean(string.Join('\n', notes), 3000, multiline: true);
    }

    public void SetPhotoQuery(string? query) => PhotoQuery = SocialText.Clean(query, SocialText.PhotoQueryMax);

    /// <summary>Troca a foto da arte. Num post aprovado, volta para rascunho (a arte mudou).</summary>
    public Result SetPhoto(string photoRef, string? credit, string? pageUrl)
    {
        if (!IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        var reference = SocialText.Clean(photoRef, 100);
        if (reference is null)
        {
            return SocialErrors.PhotoRequired;
        }

        PhotoRef = reference;
        PhotoCredit = SocialText.Clean(credit, 120);
        PhotoPageUrl = SocialText.Clean(pageUrl, 500);
        ArtChanged();
        return Result.Success();
    }

    /// <summary>Volta para a arte so com a cor da marca.</summary>
    public Result RemovePhoto()
    {
        if (!IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        if (PhotoRef is null)
        {
            return Result.Success();
        }

        PhotoRef = null;
        PhotoCredit = null;
        PhotoPageUrl = null;
        ArtChanged();
        return Result.Success();
    }

    private void ArtChanged()
    {
        ArtVersion++;
        if (Status == SocialPostStatus.Approved)
        {
            Status = SocialPostStatus.Draft;
            ApprovedAt = null;
            ApprovedByUserId = null;
            foreach (var target in _targets)
            {
                target.Reset();
            }
        }

        Touch();
    }

    /// <param name="brand">Sem registro SUSEP na marca, nada e aprovado.</param>
    /// <param name="connected">Canais com conta conectada e ativa.</param>
    public Result Approve(Guid? userId, DateTimeOffset now, SocialBrand brand, IReadOnlyCollection<SocialChannel> connected)
    {
        if (Status != SocialPostStatus.Draft)
        {
            return SocialErrors.NotDraft;
        }

        if (string.IsNullOrWhiteSpace(brand.Susep))
        {
            return SocialErrors.SusepRequired;
        }

        if (_targets.Any(t => !t.Channel.IsManual() && !connected.Contains(t.Channel)))
        {
            return SocialErrors.ChannelNotConnected;
        }

        // Alguns minutos de folga: aprovar "agora" um post marcado para agora publica no proximo minuto.
        if (ScheduledFor < now.AddMinutes(-10))
        {
            return SocialErrors.ScheduledInPast;
        }

        Status = SocialPostStatus.Approved;
        ApprovedAt = now;
        ApprovedByUserId = userId;
        Touch();
        return Result.Success();
    }

    public Result Unapprove()
    {
        if (Status != SocialPostStatus.Approved || _targets.Any(t => t.Status != SocialTargetStatus.Pending))
        {
            return SocialErrors.NotApproved;
        }

        Status = SocialPostStatus.Draft;
        ApprovedAt = null;
        ApprovedByUserId = null;
        Touch();
        return Result.Success();
    }

    /// <summary>Saiu so pelo WhatsApp do corretor (nada publicado pela Vitta nas redes): pode voltar a ser editado.</summary>
    public bool CanReopen => Status == SocialPostStatus.Published && _targets.Count > 0 && _targets.All(t => t.Channel.IsManual());

    /// <summary>
    /// Reabre um post enviado pelo WhatsApp (ex.: envio de teste) para editar e enviar de novo: volta a rascunho e o
    /// envio deixa de contar.
    /// </summary>
    public Result Reopen()
    {
        if (!CanReopen)
        {
            return SocialErrors.CannotReopen;
        }

        foreach (var t in _targets)
        {
            t.Reopen();
        }

        Status = SocialPostStatus.Draft;
        ApprovedAt = null;
        ApprovedByUserId = null;
        Touch();
        return Result.Success();
    }

    /// <summary>Copia o conteudo (rascunho novo, sem aprovacao nem envios) para a data informada.</summary>
    public Result<SocialPost> Duplicate(DateTimeOffset scheduledFor)
    {
        var copy = Create(new SocialPostContent(TopicKind, TopicLabel, InsurerId, Headline, Subtitle, Caption, GoogleSummary, Hashtags),
            scheduledFor, Channels, GeneratedBy, ComplianceWarnings);
        if (copy.IsSuccess)
        {
            copy.Value.PhotoQuery = PhotoQuery;
        }

        return copy;
    }

    public Result Discard()
    {
        if (!IsEditable)
        {
            return SocialErrors.NotEditable;
        }

        Status = SocialPostStatus.Discarded;
        Touch();
        return Result.Success();
    }

    /// <summary>Rascunho cuja hora passou sem aprovacao nunca e publicado.</summary>
    public bool ExpireIfOverdue(DateTimeOffset now)
    {
        if (Status != SocialPostStatus.Draft || ScheduledFor >= now.AddMinutes(-10))
        {
            return false;
        }

        Status = SocialPostStatus.Expired;
        Touch();
        return true;
    }

    /// <summary>Redes deste post que devem ser tentadas agora.</summary>
    public IReadOnlyList<SocialPostTarget> DueTargets(DateTimeOffset now) =>
        Status is SocialPostStatus.Approved or SocialPostStatus.Publishing && ScheduledFor <= now
            ? _targets.Where(t => !t.Channel.IsManual() && t.Status == SocialTargetStatus.Pending && (t.NextAttemptAt is null || t.NextAttemptAt <= now)).ToList()
            : [];

    /// <summary>Marca a rede como "publicando" ANTES de chamar a API externa (salvo no banco), para nao duplicar.</summary>
    public void StartPublishing(SocialChannel channel, DateTimeOffset now)
    {
        Target(channel).Start(now);
        Status = SocialPostStatus.Publishing;
        Touch();
    }

    public void SaveInstagramContainer(string containerId)
    {
        Target(SocialChannel.Instagram).ContainerId = containerId;
        Touch();
    }

    public void MarkPublished(SocialChannel channel, string? externalId, string? permalink, DateTimeOffset now)
    {
        Target(channel).Published(externalId, permalink, now);
        RefreshStatus();
    }

    /// <param name="retryable">Falha passageira (rede fora, limite de chamadas): tenta de novo mais tarde.</param>
    public void MarkFailed(SocialChannel channel, string error, bool retryable, DateTimeOffset now)
    {
        var target = Target(channel);
        var delay = retryable && target.Attempts < MaxAttempts ? RetryDelays[Math.Min(target.Attempts, RetryDelays.Length) - 1] : (TimeSpan?)null;
        target.Failed(error, delay is null ? null : now + delay);
        RefreshStatus();
    }

    /// <summary>Publicacoes que ficaram "publicando" (processo caiu): marcadas para conferencia manual, nunca repetidas.</summary>
    public bool FailStuckTargets(DateTimeOffset now)
    {
        var stuck = _targets.Where(t => t.Status == SocialTargetStatus.Publishing && t.LastAttemptAt < now - StuckAfter).ToList();
        foreach (var t in stuck)
        {
            t.Failed("A publicação foi interrompida. Confira na rede se o post saiu antes de tentar de novo.", null);
        }

        if (stuck.Count > 0)
        {
            RefreshStatus();
        }

        return stuck.Count > 0;
    }

    /// <summary>"Tentar de novo" nas redes com falha (o corretor conferiu que nao saiu).</summary>
    public Result Retry(DateTimeOffset now)
    {
        var failed = _targets.Where(t => t.Status == SocialTargetStatus.Failed).ToList();
        if (failed.Count == 0 || Status is not (SocialPostStatus.Failed or SocialPostStatus.PartiallyPublished))
        {
            return SocialErrors.NothingToRetry;
        }

        foreach (var t in failed)
        {
            t.Reset();
        }

        if (ScheduledFor > now)
        {
            ScheduledFor = now;
        }

        Status = SocialPostStatus.Publishing;
        Touch();
        return Result.Success();
    }

    /// <summary>Pode ser mandado para clientes: ja foi aprovado (SUSEP conferido) e nao foi descartado.</summary>
    public bool CanShare => Status is not (SocialPostStatus.Draft or SocialPostStatus.Discarded or SocialPostStatus.Expired);

    /// <summary>WhatsApp deste post ainda nao enviado pelo corretor (aprovado e na data ou depois).</summary>
    public bool WhatsAppPending(DateTimeOffset now) =>
        Status is not (SocialPostStatus.Draft or SocialPostStatus.Discarded or SocialPostStatus.Expired) && ScheduledFor <= now
        && _targets.Any(t => t.Channel == SocialChannel.WhatsApp && t.Status == SocialTargetStatus.Pending);

    /// <summary>O corretor mandou o post pelo proprio WhatsApp (#25). So depois de aprovado (SUSEP conferido).</summary>
    public Result MarkWhatsAppSent(DateTimeOffset now)
    {
        if (Status is SocialPostStatus.Draft or SocialPostStatus.Discarded or SocialPostStatus.Expired)
        {
            return SocialErrors.NotApproved;
        }

        if (_targets.FirstOrDefault(t => t.Channel == SocialChannel.WhatsApp) is not { } target)
        {
            return Result.Success(); // compartilhado sem o canal marcado: nada a registrar
        }

        if (target.Status != SocialTargetStatus.Published)
        {
            target.Published(null, null, now);
            RefreshStatus();
        }

        return Result.Success();
    }

    /// <summary>Situacao a partir das redes automaticas; o WhatsApp (manual) so conta quando o post e so dele.</summary>
    private void RefreshStatus()
    {
        var auto = _targets.Where(t => !t.Channel.IsManual()).ToList();
        if (auto.Count == 0)
        {
            if (_targets.All(t => t.Status == SocialTargetStatus.Published))
            {
                Status = SocialPostStatus.Published;
                Touch();
            }

            return;
        }

        if (auto.Any(t => t.Status is SocialTargetStatus.Pending or SocialTargetStatus.Publishing))
        {
            Status = SocialPostStatus.Publishing;
        }
        else if (auto.All(t => t.Status == SocialTargetStatus.Published))
        {
            Status = SocialPostStatus.Published;
        }
        else
        {
            Status = auto.Any(t => t.Status == SocialTargetStatus.Published) ? SocialPostStatus.PartiallyPublished : SocialPostStatus.Failed;
        }

        Touch();
    }

    private SocialPostTarget Target(SocialChannel channel) =>
        _targets.FirstOrDefault(t => t.Channel == channel) ?? throw new InvalidOperationException($"Post sem a rede {channel}.");
}

/// <summary>Publicacao do post numa rede.</summary>
public sealed class SocialPostTarget : Entity
{
    private SocialPostTarget() { } // EF

    internal SocialPostTarget(SocialChannel channel)
    {
        Channel = channel;
        Status = SocialTargetStatus.Pending;
    }

    public SocialChannel Channel { get; private set; }
    public SocialTargetStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? LastAttemptAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public string? ExternalId { get; private set; }
    public string? Permalink { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Instagram publica em 2 passos (container + publish). Guardar o container evita post duplicado ao retentar.</summary>
    public string? ContainerId { get; internal set; }

    internal void Start(DateTimeOffset now)
    {
        Status = SocialTargetStatus.Publishing;
        Attempts++;
        LastAttemptAt = now;
        NextAttemptAt = null;
        Touch();
    }

    internal void Published(string? externalId, string? permalink, DateTimeOffset now)
    {
        Status = SocialTargetStatus.Published;
        ExternalId = SocialText.Clean(externalId, 200);
        Permalink = SocialText.Clean(permalink, 500);
        PublishedAt = now;
        LastError = null;
        Touch();
    }

    /// <param name="retryAt">Nulo = falha definitiva.</param>
    internal void Failed(string error, DateTimeOffset? retryAt)
    {
        Status = retryAt is null ? SocialTargetStatus.Failed : SocialTargetStatus.Pending;
        NextAttemptAt = retryAt;
        LastError = SocialText.Clean(error, 500, multiline: true);
        Touch();
    }

    internal void Reopen()
    {
        Status = SocialTargetStatus.Pending;
        Attempts = 0;
        LastAttemptAt = null;
        NextAttemptAt = null;
        PublishedAt = null;
        ExternalId = null;
        Permalink = null;
        LastError = null;
        ContainerId = null;
        Touch();
    }

    internal void Reset()
    {
        if (Status == SocialTargetStatus.Published)
        {
            return;
        }

        Status = SocialTargetStatus.Pending;
        Attempts = 0;
        NextAttemptAt = null;
        LastError = null;
        ContainerId = null;
        Touch();
    }
}

/// <summary>Arte do post (PNG), guardada no banco para entrar no backup. Uma por variante.</summary>
public sealed class SocialPostImage : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }

    private SocialPostImage() { } // EF

    public Guid PostId { get; private set; }
    public PostArtVariant Variant { get; private set; }
    public int ArtVersion { get; private set; }
    public byte[] Data { get; private set; } = [];

    public static SocialPostImage Create(Guid postId, PostArtVariant variant, int artVersion, byte[] png) =>
        new() { PostId = postId, Variant = variant, ArtVersion = artVersion, Data = png };

    public void Replace(int artVersion, byte[] png)
    {
        ArtVersion = artVersion;
        Data = png;
        Touch();
    }
}

/// <summary>Foto do banco de imagens usada na arte, baixada e guardada no banco (nao depende do link externo). Uma por post.</summary>
public sealed class SocialPostPhoto : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }

    private SocialPostPhoto() { } // EF

    public Guid PostId { get; private set; }
    public string PhotoRef { get; private set; } = null!;
    public byte[] Data { get; private set; } = [];

    public static SocialPostPhoto Create(Guid postId, string photoRef, byte[] data) => new() { PostId = postId, PhotoRef = photoRef, Data = data };

    public void Replace(string photoRef, byte[] data)
    {
        PhotoRef = photoRef;
        Data = data;
        Touch();
    }
}

/// <summary>Feed = 1080x1350 (Instagram/Facebook, 4:5). Google = 1200x900 (4:3).</summary>
public enum PostArtVariant
{
    Feed = 1,
    Google = 2,
    /// <summary>Miniatura do link no WhatsApp (1200x900). Montada na hora, nunca gravada.</summary>
    Link = 3,
}
