using Vitta.Domain.Clients;
using Vitta.Domain.Common;
using Vitta.Domain.Contacts;
using Vitta.Domain.Imports;
using Vitta.Domain.Insurers;
using Vitta.Domain.Policies;
using Vitta.Domain.Portfolio;
using Vitta.Domain.Prospects;
using Vitta.Domain.Referrals;
using Vitta.Domain.Settings;
using Vitta.Domain.Social;
using Vitta.Domain.Tenants;
using Vitta.Domain.Users;

namespace Vitta.Application.Abstractions.Persistence;

// Repositorios = lado de ESCRITA (carregam agregados com tracking).
// Leituras para telas ficam nas interfaces de Abstractions/Queries, que ja devolvem DTOs.

public interface IClientRepository
{
    Task<Client?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct = default);
    Task<bool> HasPoliciesAsync(Guid clientId, CancellationToken ct = default);
    /// <summary>Id de cada cliente pelo CPF (so digitos), para ligar linhas importadas ao cadastro.</summary>
    Task<IReadOnlyDictionary<string, Guid>> IdsByCpfAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Client>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyList<Client>> ListByReferralAsync(Guid referralGroupId, CancellationToken ct = default);
    void Add(Client client);
    void Remove(Client client);
}

public interface IPolicyRepository
{
    Task<Policy?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> NumberExistsAsync(Guid insurerId, string policyNumber, CancellationToken ct = default);
    /// <summary>Apolices da seguradora (com tracking) e o CPF do cliente, para atualizar com a carteira importada.</summary>
    Task<IReadOnlyList<PolicySyncCandidate>> ListForCarrierSyncAsync(Guid insurerId, CancellationToken ct = default);
    void Add(Policy policy);
}

/// <param name="ClientCpf">CPF do cliente, so digitos.</param>
public sealed record PolicySyncCandidate(Policy Policy, string ClientCpf);

public interface IProspectRepository
{
    Task<Prospect?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Todos os prospects - usado para achar duplicados na importacao (com tracking para poder atualizar).</summary>
    Task<IReadOnlyList<Prospect>> ListAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Prospect>> ListByImportAsync(Guid importId, CancellationToken ct = default);
    Task<IReadOnlyList<Prospect>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    void Add(Prospect prospect);
    void Remove(Prospect prospect);
}

public interface IReferralGroupRepository
{
    Task<ReferralGroup?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken ct = default);
    void Add(ReferralGroup group);
    void Remove(ReferralGroup group);
}

public interface IContactLogRepository
{
    Task<ContactLog?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<ContactLog>> ListByProspectAsync(Guid prospectId, CancellationToken ct = default);
    void Add(ContactLog log);
    void Remove(ContactLog log);
}

public interface IBrokerSiteRepository
{
    Task<BrokerSite?> GetAsync(CancellationToken ct = default);
    /// <summary>Corretora ATIVA cujo site usa este dominio proprio (procura em todas as corretoras).</summary>
    Task<Guid?> FindTenantIdByHostAsync(string host, CancellationToken ct = default);
    /// <summary>Dominio ja cadastrado no site de outra corretora.</summary>
    Task<bool> HostUsedByAnotherTenantAsync(string host, CancellationToken ct = default);
    void Add(BrokerSite site);
}

public interface ISiteImageRepository
{
    Task<SiteImage?> GetAsync(string kind, CancellationToken ct = default);
    /// <summary>Versao de cada imagem (para o navegador nao usar a antiga do cache), sem carregar os bytes.</summary>
    Task<IReadOnlyDictionary<string, DateTimeOffset>> VersionsAsync(CancellationToken ct = default);
    void Add(SiteImage image);
    void Remove(SiteImage image);
}

public interface IInsurerRepository
{
    Task<IReadOnlyList<Insurer>> ListActiveAsync(CancellationToken ct = default);
    /// <summary>Catalogo sem os bytes do logo (com as inativas quando pedido).</summary>
    Task<IReadOnlyList<InsurerInfo>> ListInfoAsync(bool includeInactive, CancellationToken ct = default);
    Task<Insurer?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct = default);
    void Add(Insurer insurer);
}

public sealed record InsurerInfo(Guid Id, string Code, string Name, bool IsActive, bool HasLogo, int LogoVersion);

public interface IPortfolioImportRepository
{
    Task<PortfolioImport?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Importacao com as linhas carregadas (sem tracking).</summary>
    Task<PortfolioImport?> GetWithRowsAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsAsync(Guid insurerId, DateOnly referenceMonth, CancellationToken ct = default);
    /// <summary>Importacao imediatamente anterior ao mes informado (com as linhas carregadas).</summary>
    Task<PortfolioImport?> GetPreviousWithRowsAsync(Guid insurerId, DateOnly referenceMonth, CancellationToken ct = default);
    /// <summary>Saida/mudanca de uma importacao, com a seguradora e o mes (sem tracking).</summary>
    Task<ImportChangeInfo?> GetChangeAsync(Guid changeId, CancellationToken ct = default);
    void Add(PortfolioImport import);
    void Remove(PortfolioImport import);
}

public sealed record ImportChangeInfo(Guid ImportId, Guid InsurerId, DateOnly Month, PortfolioChange Change);

public interface IPortfolioOccurrenceRepository
{
    Task<PortfolioOccurrence?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsForChangeAsync(Guid portfolioChangeId, CancellationToken ct = default);
    void Add(PortfolioOccurrence occurrence);
    void Remove(PortfolioOccurrence occurrence);
}

public interface IUserRepository
{
    /// <summary>Procura em TODAS as corretoras (o e-mail e unico na Vitta): login e checagem de e-mail repetido.</summary>
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    /// <summary>Procura em TODAS as corretoras: so para o proprio usuario logado (validar token, trocar a propria senha).</summary>
    Task<User?> FindForAuthAsync(Guid id, CancellationToken ct = default);
    /// <summary>Usuario da corretora atual.</summary>
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Existe algum usuario em qualquer corretora (banco novo ou nao).</summary>
    Task<bool> AnyAsync(CancellationToken ct = default);
    Task<bool> AnySuperAdminAsync(CancellationToken ct = default);
    /// <summary>Usuarios da corretora atual.</summary>
    Task<IReadOnlyList<User>> ListAsync(CancellationToken ct = default);
    /// <summary>Administradores ativos (para nao deixar o sistema sem nenhum).</summary>
    Task<int> CountActiveAdminsAsync(CancellationToken ct = default);
    /// <summary>Equipe da Vitta.</summary>
    Task<IReadOnlyList<User>> ListSuperAdminsAsync(CancellationToken ct = default);
    void Add(User user);
}

public interface IImportTemplateRepository
{
    Task<ImportTemplate?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Nome ja usado por outro modelo do mesmo tipo (sem diferenciar maiusculas/acentos).</summary>
    Task<bool> NameExistsAsync(ImportTemplateKind kind, string name, Guid? exceptId, CancellationToken ct = default);
    void Add(ImportTemplate template);
    void Remove(ImportTemplate template);
}

public interface IAiSettingsRepository
{
    /// <summary>Configuracao de IA salva (nula = ninguem salvou ainda: valem os padroes do servico de IA).</summary>
    Task<AiSettings?> GetAsync(CancellationToken ct = default);
    void Add(AiSettings settings);
    void Remove(AiSettings settings);
}

public interface INotificationSettingsRepository
{
    /// <summary>Configuracao do e-mail diario (nula = ninguem configurou ainda).</summary>
    Task<NotificationSettings?> GetAsync(CancellationToken ct = default);
    void Add(NotificationSettings settings);
}

public interface IProspectImportRepository
{
    Task<ProspectImport?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(ProspectImport import);
    void Remove(ProspectImport import);
}

public interface ILeadCaptureSettingsRepository
{
    Task<LeadCaptureSettings?> GetAsync(CancellationToken ct = default);
    void Add(LeadCaptureSettings settings);
}

/// <summary>Corretoras (nao filtradas: so o superadmin, o login e as paginas publicas usam).</summary>
public interface ITenantRepository
{
    Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Tenant?> GetBySlugAsync(string slug, CancellationToken ct = default);
    Task<IReadOnlyList<TenantSummary>> ListAsync(CancellationToken ct = default);
    Task<bool> AnyAsync(CancellationToken ct = default);
    void Add(Tenant tenant);
}

/// <param name="LastAccessAt">Ultimo login de qualquer usuario da corretora.</param>
public sealed record TenantSummary(
    Guid Id, string Name, string Slug, TenantStatus Status, DateTimeOffset CreatedAt, int UserCount, DateTimeOffset? LastAccessAt);

public interface ISocialSettingsRepository
{
    Task<SocialSettings?> GetAsync(CancellationToken ct = default);
    void Add(SocialSettings settings);
}

public interface ISocialAccountRepository
{
    Task<IReadOnlyList<SocialAccount>> ListAsync(CancellationToken ct = default);
    Task<SocialAccount?> GetAsync(SocialChannel channel, CancellationToken ct = default);
    void Add(SocialAccount account);
    void Remove(SocialAccount account);
    Task<SocialConnectRequest?> GetRequestAsync(Guid id, CancellationToken ct = default);
    void AddRequest(SocialConnectRequest request);
    void RemoveRequest(SocialConnectRequest request);
}

public interface ISocialPostRepository
{
    Task<SocialPost?> GetByIdAsync(Guid id, CancellationToken ct = default);
    /// <summary>Posts do periodo (UTC), com as redes, sem tracking.</summary>
    Task<IReadOnlyList<SocialPost>> ListAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
    /// <summary>Aprovados/publicando com horario ate agora (com tracking), para o agendador.</summary>
    Task<IReadOnlyList<SocialPost>> ListDueAsync(DateTimeOffset now, CancellationToken ct = default);
    /// <summary>Rascunhos vencidos e publicacoes presas (com tracking).</summary>
    Task<IReadOnlyList<SocialPost>> ListOverdueAsync(DateTimeOffset now, CancellationToken ct = default);
    /// <summary>Datas (UTC) dos posts nao descartados a partir de <paramref name="from"/>.</summary>
    Task<IReadOnlyList<DateTimeOffset>> ScheduledDatesAsync(DateTimeOffset from, CancellationToken ct = default);
    /// <summary>Assuntos dos ultimos posts, do mais recente ao mais antigo.</summary>
    Task<IReadOnlyList<string>> RecentTopicsAsync(int take, CancellationToken ct = default);
    void Add(SocialPost post);

    Task<SocialPostImage?> GetImageAsync(Guid postId, PostArtVariant variant, CancellationToken ct = default);
    /// <summary>Arte para a URL publica (Meta/Google buscam a imagem): procura em todas as corretoras, so de posts aprovados/publicando.</summary>
    Task<SocialPostImage?> GetPublicImageAsync(Guid postId, PostArtVariant variant, CancellationToken ct = default);
    /// <summary>Post para a pagina publica: procura em todas as corretoras, so os ja aprovados, sem tracking.</summary>
    Task<SocialPost?> GetPublicAsync(Guid postId, CancellationToken ct = default);
    void AddImage(SocialPostImage image);

    /// <summary>Foto do banco de imagens guardada para o post (com tracking).</summary>
    Task<SocialPostPhoto?> GetPhotoAsync(Guid postId, CancellationToken ct = default);
    void AddPhoto(SocialPostPhoto photo);
    void RemovePhoto(SocialPostPhoto photo);
}
