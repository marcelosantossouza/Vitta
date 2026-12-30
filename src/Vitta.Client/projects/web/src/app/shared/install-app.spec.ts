import { TestBed } from '@angular/core/testing';
import { InstallApp } from './install-app';

describe('InstallApp', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => document.querySelectorAll('link[rel="manifest"], meta[name="apple-mobile-web-app-title"]').forEach(e => e.remove()));

  const offer = (prompt = vi.fn().mockResolvedValue({ outcome: 'accepted' })) => {
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), { prompt });
    window.dispatchEvent(event);
    return { event, prompt };
  };

  it('no computador so aparece quando o navegador oferece, e a oferta vale uma vez', async () => {
    const app = TestBed.inject(InstallApp);
    expect(app.available()).toBe(false);
    const { event, prompt } = offer();
    expect(event.defaultPrevented).toBe(true);
    expect(app.available()).toBe(true);
    expect(await app.install()).toBe(true);
    expect(prompt).toHaveBeenCalledOnce();
    expect(await app.install()).toBe(false);
  });

  it('some depois de instalado', () => {
    const app = TestBed.inject(InstallApp);
    offer();
    window.dispatchEvent(new Event('appinstalled'));
    expect(app.available()).toBe(false);
  });

  it('liga o manifest uma vez so', () => {
    const app = TestBed.inject(InstallApp);
    app.enable();
    app.enable();
    expect(document.querySelectorAll('link[rel="manifest"]').length).toBe(1);
  });
});
