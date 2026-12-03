namespace Vitta.Domain.Common;

/// <summary>
/// Dado que pertence a uma corretora. O banco preenche o TenantId ao salvar (com a corretora da requisicao)
/// e so devolve registros da corretora atual (filtro global no EF).
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
