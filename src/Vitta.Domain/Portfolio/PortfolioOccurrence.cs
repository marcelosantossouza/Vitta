using Vitta.Domain.Common;

namespace Vitta.Domain.Portfolio;

/// <summary>O que aconteceu com o cliente que saiu ou mudou na carteira.</summary>
public enum OccurrenceCategory
{
    /// <summary>Migracao de plano: a apolice antiga sai e entra uma nova (receita volta, as vezes maior).</summary>
    PlanMigration = 1,
    /// <summary>Alteracao de apolice ou de convenio (ex.: troca de forma de pagamento) que tira a linha da planilha por um tempo.</summary>
    PolicyChange = 2,
    CancelledByClient = 3,
    /// <summary>Inadimplencia (falta de pagamento).</summary>
    NonPayment = 4,
    /// <summary>Cliente transferiu a corretagem para outro corretor.</summary>
    BrokerChange = 5,
    Death = 6,
    Other = 7,
}

/// <summary>Perda real de receita ou so adiamento (a receita volta depois).</summary>
public enum OccurrenceImpact
{
    Loss = 1,
    Deferral = 2,
}

public static class OccurrenceCategories
{
    /// <summary>Impacto de cada categoria. "Outro" nao tem impacto fixo: quem marca escolhe (padrao: perda).</summary>
    public static OccurrenceImpact? FixedImpactOf(OccurrenceCategory category) => category switch
    {
        OccurrenceCategory.PlanMigration or OccurrenceCategory.PolicyChange => OccurrenceImpact.Deferral,
        OccurrenceCategory.Other => null,
        _ => OccurrenceImpact.Loss,
    };
}

/// <summary>Quem/qual apolice a ocorrencia explica (vem da saida da importacao ou do cadastro do cliente).</summary>
/// <param name="PortfolioChangeId">Saida/mudanca da importacao que a ocorrencia explica; nulo quando marcada antes de importar.</param>
public sealed record OccurrenceTarget(
    Guid? ClientId, string HolderName, string? HolderCpf, Guid? InsurerId, string? PolicyNumber, Guid? PolicyId, Guid? PortfolioChangeId);

/// <summary>O que o corretor informa (e pode editar depois).</summary>
/// <param name="Impact">So vale para "Outro"; nas demais categorias o impacto e o da categoria.</param>
/// <param name="ExpectedReturnMonth">So adiamento: mes em que a receita deve voltar.</param>
/// <param name="ExpectedRevenue">So adiamento: receita (comissao) esperada no mes de volta.</param>
/// <param name="ReplacementPolicyNumber">Migracao: nº da apolice nova (pode ainda nao estar cadastrada).</param>
public sealed record OccurrenceDetails(
    OccurrenceCategory Category,
    OccurrenceImpact? Impact,
    string? Description,
    DateOnly ReferenceMonth,
    DateOnly? ExpectedReturnMonth,
    decimal? ExpectedRevenue,
    Guid? ReplacementPolicyId,
    string? ReplacementPolicyNumber);

/// <summary>
/// Ocorrencia da carteira: explica uma saida ou mudanca de cliente (categoria + descricao). Pode ser marcada antes da
/// importacao (direto no cliente) ou depois (na saida da importacao). Fica no historico do cliente com data, hora e quem marcou.
/// </summary>
public sealed class PortfolioOccurrence : AggregateRoot, ITenantOwned
{
    public const int MaxDescription = 1000;

    /// <summary>Corretora dona do registro (preenchida pelo banco ao salvar).</summary>
    public Guid TenantId { get; private set; }

    private PortfolioOccurrence() { } // EF

    public Guid? ClientId { get; private set; }
    public string HolderName { get; private set; } = null!;
    /// <summary>CPF (so digitos): liga a ocorrencia a saida da importacao quando foi marcada antes.</summary>
    public string? HolderCpf { get; private set; }
    public Guid? InsurerId { get; private set; }
    public string? PolicyNumber { get; private set; }
    public Guid? PolicyId { get; private set; }
    public Guid? PortfolioChangeId { get; private set; }

    /// <summary>Mes da saida/mudanca (primeiro dia).</summary>
    public DateOnly ReferenceMonth { get; private set; }
    public OccurrenceCategory Category { get; private set; }
    public OccurrenceImpact Impact { get; private set; }
    public string? Description { get; private set; }
    public DateOnly? ExpectedReturnMonth { get; private set; }
    public decimal? ExpectedRevenue { get; private set; }
    /// <summary>Migracao: apolice nova (a antiga nao conta como perda).</summary>
    public Guid? ReplacementPolicyId { get; private set; }
    public string? ReplacementPolicyNumber { get; private set; }

    public Guid? MarkedById { get; private set; }
    /// <summary>Nome de quem marcou, guardado na hora.</summary>
    public string? MarkedByName { get; private set; }
    public string? UpdatedByName { get; private set; }

    public bool IsDeferral => Impact == OccurrenceImpact.Deferral;

    public static Result<PortfolioOccurrence> Create(OccurrenceTarget target, OccurrenceDetails details, Guid? userId, string? userName)
    {
        if (string.IsNullOrWhiteSpace(target.HolderName))
        {
            return OccurrenceErrors.HolderRequired;
        }

        var occurrence = new PortfolioOccurrence
        {
            ClientId = target.ClientId,
            HolderName = Limit(target.HolderName, 200)!,
            HolderCpf = Digits(target.HolderCpf) is { Length: 11 } cpf ? cpf : null,
            InsurerId = target.InsurerId,
            PolicyNumber = Limit(target.PolicyNumber, 50),
            PolicyId = target.PolicyId,
            PortfolioChangeId = target.PortfolioChangeId,
            MarkedById = userId,
            MarkedByName = Limit(userName, 120),
        };
        var applied = occurrence.Apply(details);
        return applied.IsFailure ? applied.Error : occurrence;
    }

    public Result Update(OccurrenceDetails details, string? userName)
    {
        var applied = Apply(details);
        if (applied.IsSuccess)
        {
            UpdatedByName = Limit(userName, 120);
            Touch();
        }

        return applied;
    }

    /// <summary>O cliente foi cadastrado depois (a saida veio de alguem sem cadastro).</summary>
    public void LinkClient(Guid clientId)
    {
        if (ClientId != clientId)
        {
            ClientId = clientId;
            Touch();
        }
    }

    private Result Apply(OccurrenceDetails d)
    {
        if (!Enum.IsDefined(d.Category))
        {
            return OccurrenceErrors.InvalidCategory;
        }

        if (d.Impact is { } chosen && !Enum.IsDefined(chosen))
        {
            return OccurrenceErrors.InvalidCategory;
        }

        var impact = OccurrenceCategories.FixedImpactOf(d.Category) ?? d.Impact ?? OccurrenceImpact.Loss;
        var month = PortfolioImport.FirstDayOf(d.ReferenceMonth);
        DateOnly? returnMonth = null;
        decimal? revenue = null;
        if (impact == OccurrenceImpact.Deferral)
        {
            returnMonth = d.ExpectedReturnMonth is { } r ? PortfolioImport.FirstDayOf(r) : null;
            if (returnMonth < month)
            {
                return OccurrenceErrors.ReturnBeforeExit;
            }

            if (d.ExpectedRevenue is < 0)
            {
                return OccurrenceErrors.NegativeRevenue;
            }

            revenue = d.ExpectedRevenue is { } v ? Math.Round(v, 2) : null;
        }

        var description = d.Description?.Trim();
        if (description is { Length: > MaxDescription })
        {
            return OccurrenceErrors.DescriptionTooLong;
        }

        Category = d.Category;
        Impact = impact;
        Description = string.IsNullOrEmpty(description) ? null : description;
        ReferenceMonth = month;
        ExpectedReturnMonth = returnMonth;
        ExpectedRevenue = revenue;
        // So migracao/alteracao (adiamento) liga a apolice nova.
        ReplacementPolicyId = impact == OccurrenceImpact.Deferral ? d.ReplacementPolicyId : null;
        ReplacementPolicyNumber = impact == OccurrenceImpact.Deferral ? Limit(d.ReplacementPolicyNumber, 50) : null;
        return Result.Success();
    }

    private static string? Limit(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var v && v.Length > max ? v[..max] : value.Trim();

    private static string Digits(string? value) => new((value ?? string.Empty).Where(char.IsDigit).ToArray());
}

public static class OccurrenceErrors
{
    public static readonly Error HolderRequired = Error.Validation("Occurrence.HolderRequired", "Informe o cliente da ocorrência.");
    public static readonly Error InvalidCategory = Error.Validation("Occurrence.InvalidCategory", "Categoria inválida.");
    public static readonly Error ReturnBeforeExit = Error.Validation("Occurrence.ReturnBeforeExit", "O mês de volta não pode ser antes do mês da saída.");
    public static readonly Error NegativeRevenue = Error.Validation("Occurrence.NegativeRevenue", "O valor esperado não pode ser negativo.");
    public static readonly Error DescriptionTooLong = Error.Validation("Occurrence.DescriptionTooLong", $"A descrição pode ter até {PortfolioOccurrence.MaxDescription} caracteres.");
    public static readonly Error TargetRequired = Error.Validation("Occurrence.TargetRequired", "Escolha a saída da importação ou o cliente.");
    public static readonly Error AlreadyExplained = Error.Conflict("Occurrence.AlreadyExplained", "Esta saída já tem uma ocorrência. Edite a que existe.");
    public static readonly Error ChangeNotFound = Error.NotFound("Occurrence.ChangeNotFound", "Saída da importação não encontrada.");
    public static readonly Error NotFound = Error.NotFound("Occurrence.NotFound", "Ocorrência não encontrada.");
}

/// <summary>Saida/mudanca de uma importacao, do jeito que o casamento com as ocorrencias precisa.</summary>
public sealed record ChangeRef(Guid Id, Guid InsurerId, DateOnly Month, string? HolderCpf, string PolicyNumber);

/// <summary>
/// Liga saidas/mudancas das importacoes as ocorrencias. Primeiro pela saida marcada (id); depois, para ocorrencias
/// marcadas antes de importar (ou cuja importacao foi refeita), pelo CPF + seguradora + apolice, num intervalo de meses.
/// </summary>
public static class OccurrenceMatcher
{
    /// <summary>Ocorrencia marcada ate 2 meses antes da saida (o corretor soube antes) ou 1 depois.</summary>
    public const int MonthsBefore = 2;
    public const int MonthsAfter = 1;

    public static IReadOnlyDictionary<Guid, PortfolioOccurrence> Match(IEnumerable<ChangeRef> changes, IEnumerable<PortfolioOccurrence> occurrences)
    {
        var list = changes.ToList();
        var pool = occurrences.ToList();
        var result = new Dictionary<Guid, PortfolioOccurrence>();
        var used = new HashSet<Guid>();
        var changeIds = list.Select(c => c.Id).ToHashSet();

        foreach (var o in pool.Where(o => o.PortfolioChangeId is { } id && changeIds.Contains(id)))
        {
            if (result.TryAdd(o.PortfolioChangeId!.Value, o))
            {
                used.Add(o.Id);
            }
        }

        // Sem id valido: a mais proxima do mes da saida.
        foreach (var c in list.Where(c => !result.ContainsKey(c.Id) && c.HolderCpf is not null))
        {
            var match = pool
                .Where(o => !used.Contains(o.Id) && (o.PortfolioChangeId is null || !changeIds.Contains(o.PortfolioChangeId.Value)))
                .Where(o => o.HolderCpf == c.HolderCpf && (o.InsurerId is null || o.InsurerId == c.InsurerId))
                .Where(o => o.PolicyNumber is null || !LooksLikePolicy(c.PolicyNumber) || PolicyKey(o.PolicyNumber) == PolicyKey(c.PolicyNumber))
                .Where(o => o.ReferenceMonth >= c.Month.AddMonths(-MonthsBefore) && o.ReferenceMonth <= c.Month.AddMonths(MonthsAfter))
                .OrderBy(o => Math.Abs(MonthIndex(o.ReferenceMonth) - MonthIndex(c.Month)))
                .ThenByDescending(o => o.CreatedAt)
                .FirstOrDefault();
            if (match is not null)
            {
                result[c.Id] = match;
                used.Add(match.Id);
            }
        }

        return result;
    }

    // Sem nº da apolice, a saida e identificada por "CPF 999... · data" (ver PortfolioRow.DisplayId).
    private static bool LooksLikePolicy(string policyNumber) => !policyNumber.StartsWith("CPF ", StringComparison.Ordinal);

    private static int MonthIndex(DateOnly d) => d.Year * 12 + d.Month;

    private static string PolicyKey(string policyNumber) => policyNumber.Trim().TrimStart('0').ToUpperInvariant();
}
