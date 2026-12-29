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
    public Guid ClientId { get; private set; }
    public DeliveryStatus Status { get; private set; }
    public DateTimeOffset At { get; private set; }
    public Guid? UserId { get; private set; }

    public static SocialPostDelivery Create(Guid postId, Guid clientId, DeliveryStatus status, DateTimeOffset now, Guid? userId) =>
        new() { PostId = postId, ClientId = clientId, Status = status, At = now, UserId = userId };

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
