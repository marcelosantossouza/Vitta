using Vitta.Domain.Social;

namespace Vitta.Application.Abstractions.Social;

/// <summary>Configuracao do postador. Secao "Social" (variaveis Social__*).</summary>
public sealed class SocialOptions
{
    public const string SectionName = "Social";

    /// <summary>Chave (base64, 32 bytes) que cifra os tokens das redes. Fica no .env, NUNCA no banco.</summary>
    public string? TokenKey { get; init; }

    /// <summary>
    /// Endereco publico da API pelo dominio principal (ex.: https://usevitta.duckdns.org). Usado no callback do OAuth
    /// (cadastrado na Meta e no Google) e nas URLs das artes, que a Meta e o Google baixam.
    /// </summary>
    public string? PublicBaseUrl { get; init; }

    /// <summary>Simula as redes (login e publicacao) sem chamar Meta/Google. Padrao em desenvolvimento e testes.</summary>
    public bool DryRun { get; init; }

    /// <summary>Escolha feita na area da Vitta (vale na hora, sem reiniciar). Nulo = <see cref="DryRun"/> do .env.</summary>
    public bool? DryRunOverride { get; set; }

    /// <summary>Modo simulado valendo agora.</summary>
    public bool EffectiveDryRun => DryRunOverride ?? DryRun;

    public MetaOptions Meta { get; init; } = new();
    public GoogleOptions Google { get; init; } = new();
    public PhotoOptions Photos { get; init; } = new();

    public sealed class MetaOptions
    {
        public string? AppId { get; init; }
        public string? AppSecret { get; init; }
        public string GraphVersion { get; init; } = "v23.0";
    }

    public sealed class GoogleOptions
    {
        public string? ClientId { get; init; }
        public string? ClientSecret { get; init; }
    }

    /// <summary>Banco de fotos gratuito (uso comercial liberado). Uma chave para todas as corretoras; com as duas, vale o Pixabay.</summary>
    public sealed class PhotoOptions
    {
        public string? PixabayApiKey { get; init; }

        /// <summary>Alternativa (o Pexels pausou chaves novas em dez/2026); tambem baixa fotos de posts antigos.</summary>
        public string? PexelsApiKey { get; init; }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(PixabayApiKey) || !string.IsNullOrWhiteSpace(PexelsApiKey);

        /// <summary>Nome do banco em uso, para a area da Vitta (nulo = sem chave).</summary>
        public string? Provider => !string.IsNullOrWhiteSpace(PixabayApiKey) ? "Pixabay" : !string.IsNullOrWhiteSpace(PexelsApiKey) ? "Pexels" : null;
    }

    public bool IsConfigured(SocialNetwork network) =>
        EffectiveDryRun || network switch
        {
            SocialNetwork.Meta => !string.IsNullOrWhiteSpace(Meta.AppId) && !string.IsNullOrWhiteSpace(Meta.AppSecret),
            SocialNetwork.Google => !string.IsNullOrWhiteSpace(Google.ClientId) && !string.IsNullOrWhiteSpace(Google.ClientSecret),
            _ => false,
        };

    public string CallbackUrl(SocialNetwork network) =>
        $"{(PublicBaseUrl ?? string.Empty).TrimEnd('/')}/api/social/oauth/{network.ToString().ToLowerInvariant()}/callback";
}

/// <summary>Cifra/assina segredos (tokens das redes, state do OAuth, URL publica da arte). AES-GCM com a chave do .env.</summary>
public interface ISecretProtector
{
    /// <summary>Falso = Social__TokenKey nao configurada: nada de conectar redes.</summary>
    bool IsConfigured { get; }
    string Protect(string plaintext);
    /// <summary>Lanca <see cref="SecretProtectionException"/> se o texto foi alterado ou a chave mudou.</summary>
    string Unprotect(string protectedText);
    /// <summary>Assinatura curta (HMAC) para URLs.</summary>
    string Sign(string data);
    bool Verify(string data, string signature);
}

public sealed class SecretProtectionException(string message, Exception? inner = null) : Exception(message, inner);

/// <param name="Logo">PNG/JPG/WebP do logo (Site), ou nulo.</param>
/// <param name="Photo">Foto do banco de imagens (JPG), ou nula = fundo na cor da marca.</param>
public sealed record PostArtSpec(string Headline, string? Subtitle, string? TopicLabel, SocialBrand Brand, byte[]? Logo, byte[]? Photo = null);

/// <summary>Monta a arte do post com a marca da corretora (PNG).</summary>
public interface IPostArtRenderer
{
    byte[] Render(PostArtSpec spec, PostArtVariant variant);
    /// <summary>Versao leve (JPEG) de uma arte pronta, com no maximo a largura dada.</summary>
    byte[] ToJpeg(byte[] png, int maxWidth);
}

// ---------- Banco de fotos ----------

/// <param name="Ref">Identificador estavel ("pixabay:12345" ou "pexels:12345").</param>
/// <param name="ThumbUrl">Miniatura para escolher no editor.</param>
/// <param name="PageUrl">Pagina da foto no banco (credito).</param>
public sealed record StockPhoto(string Ref, string ThumbUrl, string Photographer, string? PhotographerUrl, string PageUrl, string? Alt,
    int Width, int Height);

public sealed record StockPhotoFile(StockPhoto Photo, byte[] Data);

/// <summary>Busca e baixa fotos de um banco gratuito. Lanca <see cref="StockPhotoException"/> se o banco nao responder.</summary>
public interface IStockPhotoService
{
    /// <summary>Falso = sem chave no servidor: posts so com a arte de cor.</summary>
    bool IsEnabled { get; }

    /// <summary>"Pixabay" ou "Pexels" (nulo = desligado).</summary>
    string? ProviderName { get; }

    /// <param name="locale">"pt-BR" para buscas digitadas pelo corretor; nulo = ingles (buscas da IA).</param>
    Task<IReadOnlyList<StockPhoto>> SearchAsync(string query, int page, int perPage, string? locale, CancellationToken ct = default);

    /// <summary>Baixa a foto em tamanho bom para a arte. Nulo = a foto nao existe mais.</summary>
    Task<StockPhotoFile?> DownloadAsync(string photoRef, CancellationToken ct = default);
}

public sealed class StockPhotoException(string message, Exception? inner = null) : Exception(message, inner);

// ---------- Redes ----------

/// <summary>Erro de uma rede. Retryable = passageiro (fora do ar, limite); AuthExpired = conta precisa reconectar.</summary>
public sealed class SocialApiException(string message, bool retryable = false, bool authExpired = false, Exception? inner = null)
    : Exception(message, inner)
{
    public bool Retryable { get; } = retryable;
    public bool AuthExpired { get; } = authExpired;
}

/// <summary>Tokens devolvidos pelo login. ExpiresAt nulo = nao expira.</summary>
public sealed record OAuthTokens(string AccessToken, string? RefreshToken, DateTimeOffset? ExpiresAt);

/// <summary>Pagina do Facebook (com o token dela) e o Instagram profissional ligado a ela, se houver.</summary>
public sealed record MetaPage(string PageId, string PageName, string PageAccessToken, string? InstagramUserId, string? InstagramUsername);

/// <summary>Ficha do Google Meu Negocio.</summary>
/// <param name="AccountName">"accounts/123".</param>
/// <param name="LocationName">"locations/456".</param>
public sealed record GoogleLocation(string AccountName, string LocationName, string Title, string? Address);

public sealed record PublishedPost(string? ExternalId, string? Permalink);

public interface IMetaClient
{
    string AuthorizeUrl(string state, string redirectUri);
    /// <summary>Troca o code por um token de usuario de longa duracao (~60 dias).</summary>
    Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct);
    /// <summary>Paginas que a pessoa administra; o token de Pagina derivado do token longo nao expira.</summary>
    Task<IReadOnlyList<MetaPage>> ListPagesAsync(string userAccessToken, CancellationToken ct);
    Task<PublishedPost> PublishFacebookPhotoAsync(string pageId, string pageToken, string imageUrl, string message, CancellationToken ct);
    /// <summary>Passo 1 do Instagram: cria o container da imagem. Devolve o id.</summary>
    Task<string> CreateInstagramContainerAsync(string igUserId, string token, string imageUrl, string caption, CancellationToken ct);
    /// <summary>Passo 2 do Instagram: publica o container.</summary>
    Task<PublishedPost> PublishInstagramContainerAsync(string igUserId, string token, string containerId, CancellationToken ct);
}

public interface IGoogleBusinessClient
{
    string AuthorizeUrl(string state, string redirectUri);
    Task<OAuthTokens> ExchangeCodeAsync(string code, string redirectUri, CancellationToken ct);
    Task<OAuthTokens> RefreshAsync(string refreshToken, CancellationToken ct);
    Task<IReadOnlyList<GoogleLocation>> ListLocationsAsync(string accessToken, CancellationToken ct);
    /// <param name="actionUrl">Link do botao "Saiba mais".</param>
    Task<PublishedPost> CreateLocalPostAsync(string accessToken, string accountName, string locationName, string summary,
        string imageUrl, string? actionUrl, CancellationToken ct);
}
