/**
 * Enviar pelo WhatsApp do próprio corretor (#25), sem API paga.
 * Celular: abre o compartilhar do sistema com a imagem e o texto (o corretor escolhe conversa, grupo, lista ou Status).
 * Computador (ou navegador sem compartilhar arquivos): baixa a imagem, copia o texto e abre o WhatsApp com o texto pronto.
 */
export type WhatsAppResult = 'shared' | 'fallback' | 'cancelled';

export interface WhatsAppShare {
  image: Blob;
  fileName: string;
  text: string;
  /** Número no formato do wa.me (55 + DDD + número): abre a conversa da pessoa. Sem número, o corretor escolhe. */
  phone?: string | null;
}

export function waLink(text: string, phone?: string | null): string {
  return `https://wa.me/${phone ?? ''}?text=${encodeURIComponent(text)}`;
}

async function copy(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}

function download(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** Celular ou tablet com compartilhar de arquivos (o desktop do Chrome também tem, mas lá o WhatsApp Web não aparece). */
function isTouchDevice(): boolean {
  return window.matchMedia?.('(pointer: coarse)').matches ?? false;
}

export async function shareOnWhatsApp(s: WhatsAppShare): Promise<WhatsAppResult> {
  const file = new File([s.image], s.fileName, { type: s.image.type || 'image/png' });
  // Alguns apps ignoram o texto quando vai junto com a imagem: deixamos copiado para colar na legenda.
  await copy(s.text);
  if (isTouchDevice() && typeof navigator.canShare === 'function' && navigator.canShare({ files: [file] })) {
    try {
      await navigator.share({ files: [file], text: s.text });
      return 'shared';
    } catch (e) {
      if ((e as DOMException)?.name === 'AbortError') {
        return 'cancelled';
      }
      // Falhou o compartilhar: segue para o plano B.
    }
  }

  download(s.image, s.fileName);
  window.open(waLink(s.text, s.phone), '_blank', 'noopener');
  return 'fallback';
}

/** Texto do post para o WhatsApp: legenda e no máximo 3 hashtags (no WhatsApp hashtag não ajuda). */
export function whatsAppPostText(caption: string, hashtags: string[]): string {
  const tags = hashtags.slice(0, 3).join(' ');
  return tags ? `${caption.trim()}\n\n${tags}` : caption.trim();
}
