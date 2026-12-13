namespace Vitta.Application.Abstractions.Tenancy;

/// <summary>
/// Corretora da requisicao atual (ou do trabalho em segundo plano). O banco so le e grava dados dela.
/// Sem corretora definida, nenhuma consulta devolve dados e salvar dado de corretora falha.
/// </summary>
public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>Define a corretora: login (token), endereco das paginas publicas ou agendador.</summary>
    void Use(Guid? tenantId);
}

/// <summary>Implementacao por escopo (uma por requisicao/escopo de DI).</summary>
public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    public void Use(Guid? tenantId) => TenantId = tenantId;
}

/// <summary>Enderecos das corretoras. Secao "Tenancy" da configuracao.</summary>
public sealed class TenancyOptions
{
    public const string SectionName = "Tenancy";

    /// <summary>Dominio base: cada corretora ganha {slug}.{BaseDomain}. Ex.: usevitta.duckdns.org.</summary>
    public string? BaseDomain { get; init; }

    /// <summary>Corretora das paginas publicas quando o endereco nao indica nenhuma (dominio principal).</summary>
    public string? DefaultSlug { get; init; }

    /// <summary>Nome da corretora padrao criada num banco novo (depois e editavel na area da Vitta).</summary>
    public string? DefaultName { get; init; }
}
