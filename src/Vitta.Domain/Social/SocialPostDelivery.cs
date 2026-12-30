using Vitta.Domain.Common;

namespace Vitta.Domain.Social;

public enum DeliveryStatus
{
    Sent = 1,
    /// <summary>O corretor pulou este cliente neste post.</summary>
    Skipped = 2,
}

/// <summary>
/// Post enviado (ou pulado) para um cliente pelo WhatsApp do corretor (#33): um por post e cliente, para a fila
/// continuar de onde parou e nunca repetir.
/// </summary>
public sealed class SocialPostDelivery : Entity, ITenantOwned
{
    public Guid TenantId { get; private set; }

    private SocialPostDelivery() { } // EF

    public Guid PostId { get; private set; }
    /// <summary>Cliente ou prospect (#38): sempre um dos dois.</summary>
    public Guid? ClientId { get; private set; }
    public Guid? ProspectId { get; private set; }
    public Guid ContactId => ClientId ?? ProspectId!.Value;
    public DeliveryStatus Status { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid? UserId { get; private set; }

    public static SocialPostDelivery Create(Guid postId, Guid clientId, DeliveryStatus status, DateTimeOffset now, Guid? userId) =>
        new() { PostId = postId, ClientId = clientId, Status = status, At = now, UserId = userId };

    public static SocialPostDelivery ForProspect(Guid postId, Guid prospectId, DeliveryStatus status, DateTimeOffset now, Guid? userId) =>
        new() { PostId = postId, ProspectId = prospectId, Status = status, At = now, UserId = userId };

    /// <summary>Prospect virou cliente: o post ja recebido continua contando, para nao mandar de novo.</summary>
    public void MoveToClient(Guid clientId)
    {
        (ClientId, ProspectId) = (clientId, null);
        Touch();
    }

    /// <summary>Pulado que depois foi enviado. Enviado nunca volta a "pulado" (para isso existe o desfazer).</summary>
    public bool MarkSent(DateTimeOffset now, Guid? userId)
    {
        if (Status == DeliveryStatus.Sent)
        {
            return false;
        }

        (Status, At, UserId) = (DeliveryStatus.Sent, now, userId);
        Touch();
        return true;
    }
}
