/** Reduz a imagem no navegador antes de enviar (capa ate 1600px, logo ate 400px). */
export function resizeImage(file: File, maxSide: number): Promise<Blob> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => {
      const scale = Math.min(1, maxSide / Math.max(img.width, img.height));
      const canvas = document.createElement('canvas');
      canvas.width = Math.round(img.width * scale);
      canvas.height = Math.round(img.height * scale);
      canvas.getContext('2d')!.drawImage(img, 0, 0, canvas.width, canvas.height);
      URL.revokeObjectURL(img.src);
      // Logo em PNG (mantem fundo transparente); capa em JPEG (bem menor).
      canvas.toBlob(b => (b ? resolve(b) : reject(new Error('blob'))), maxSide <= 400 ? 'image/png' : 'image/jpeg', 0.85);
    };
    img.onerror = () => reject(new Error('Imagem inválida.'));
    img.src = URL.createObjectURL(file);
  });
}

