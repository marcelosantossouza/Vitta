import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PostQueueDto, ProspectsApi, SocialApi, SocialPostDto } from '@vitta/core';
import { of, throwError } from 'rxjs';
import { PostQueue } from './post-queue';

const client = (id: string, name: string, hasActivePolicy = true) =>
  ({ clientId: id, name, phone: `55219888877${id}`, greeting: `Oi, ${name}!`, hasActivePolicy, status: null, at: null, isProspect: false, askedContact: false });

describe('PostQueue', () => {
  let api: Record<string, ReturnType<typeof vi.fn>>;
  let queue: PostQueueDto;
  const setMessages = vi.fn(() => of(undefined));
  const post = { id: 'p1', headline: 'Título', targets: [{ channel: 'WhatsApp', status: 'Pending' }] } as unknown as SocialPostDto;

  const create = (): ComponentFixture<PostQueue> => {
    const f = TestBed.createComponent(PostQueue);
    f.componentRef.setInput('post', post);
    f.detectChanges();
    return f;
  };
  const find = (f: ComponentFixture<PostQueue>, text: string): HTMLElement => {
    const el = [...(f.nativeElement as HTMLElement).querySelectorAll<HTMLElement>('a, button')].find(e => e.textContent!.includes(text));
    if (!el) throw new Error(`"${text}" não está na tela: ${f.nativeElement.textContent}`);
    return el;
  };
  /** Clica e devolve o href do momento em que o navegador seguiria o link. */
  const click = async (f: ComponentFixture<PostQueue>, text: string): Promise<string | null> => {
    const el = find(f, text);
    let href: string | null = null;
    f.nativeElement.querySelector('.dialog').addEventListener('click', (e: Event) => { href = el.getAttribute('href'); e.preventDefault(); }, { once: true });
    el.click();
    await new Promise(r => setTimeout(r, 5));
    f.detectChanges();
    return href;
  };

  beforeEach(() => {
    localStorage.clear();
    queue = { body: 'Texto & link', link: 'https://v/p', suggestedPerDay: 30, sentToday: 0, withoutPhone: 0, optedOut: 0, samePhone: 0, prospectCount: 1,
      clients: [client('11', 'Ana'), client('22', 'Bia'), client('33', 'Caio', false)] };
    api = { postQueue: vi.fn(() => of(queue)), markDelivery: vi.fn(() => of(undefined)), markWhatsAppSent: vi.fn(() => of(undefined)),
      undoDelivery: vi.fn(() => of(undefined)), setClientMessages: vi.fn(() => of(undefined)) };
    TestBed.configureTestingModule({ providers: [{ provide: SocialApi, useValue: api }, { provide: ProspectsApi, useValue: { setMessages } }] });
  });

  it('abre cada conversa certa, registra e conclui o post no fim', async () => {
    const f = create();
    expect(await click(f, 'Abrir a conversa')).toBe('https://wa.me/5521988887711?text=Oi%2C%20Ana!%0A%0ATexto%20%26%20link');
    expect(api['markDelivery']).not.toHaveBeenCalled();
    expect(await click(f, 'Enviei, abrir Bia')).toContain('wa.me/5521988887722');
    expect(api['markDelivery']).toHaveBeenLastCalledWith('p1', '11', false);
    expect(await click(f, 'Enviei, abrir Caio')).toContain('wa.me/5521988887733');
    expect(api['markWhatsAppSent']).not.toHaveBeenCalled();
    await click(f, 'Enviei');
    expect(api['markDelivery']).toHaveBeenCalledTimes(3);
    expect(api['markWhatsAppSent']).toHaveBeenCalledTimes(1);
    expect(localStorage.length).toBe(0);
  });

  it('volta na conversa aberta se o celular fechou o Vitta', async () => {
    const first = create();
    await click(first, 'Abrir a conversa');
    first.destroy();
    expect(create().nativeElement.textContent).toContain('Enviou a mensagem para Ana?');
  });

  it('sem internet guarda o envio e registra depois', async () => {
    api['markDelivery'].mockReturnValue(throwError(() => new HttpErrorResponse({ status: 0 })));
    const f = create();
    await click(f, 'Abrir a conversa');
    await click(f, 'Enviei, abrir Bia');
    expect(f.nativeElement.textContent).toContain('1 envio(s) ainda não registrado(s)');
    f.destroy();
    api['markDelivery'].mockReset().mockReturnValue(of(undefined));
    const again = create();
    expect(api['markDelivery']).toHaveBeenCalledWith('p1', '11', false);
    expect(again.nativeElement.textContent).toContain('Enviou a mensagem para Bia?');
  });

  it('sugere parar ao chegar no limite do dia', async () => {
    queue.sentToday = 29;
    const f = create();
    await click(f, 'Abrir a conversa');
    expect(() => find(f, 'abrir Bia')).toThrow();
    await click(f, 'Enviei');
    expect(f.nativeElement.textContent).toContain('Você já enviou 30 mensagens hoje');
    await click(f, 'Enviar mais agora');
    find(f, 'Abrir a conversa');
  });

  it('inclui prospects só com a caixa marcada e lembra ao reabrir', async () => {
    const duda = { ...client('44', 'Duda', false), isProspect: true };
    api['postQueue'].mockImplementation((_: string, prospects: boolean) => of(prospects ? { ...queue, clients: [duda] } : queue));
    const f = create();
    expect(f.nativeElement.textContent).not.toContain('Duda');
    const box = [...f.nativeElement.querySelectorAll('label')].find((l: HTMLElement) => l.textContent!.includes('Incluir prospects (1)')).querySelector('input');
    box.click();
    f.detectChanges();
    expect(api['postQueue']).toHaveBeenLastCalledWith('p1', true);
    expect(f.nativeElement.textContent).toContain('Duda');
    f.destroy();
    const again = create();
    expect(api['postQueue']).toHaveBeenLastCalledWith('p1', true);
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    await click(again, 'Não quer receber');
    expect(setMessages).toHaveBeenCalledWith('44', false);
    expect(api['setClientMessages']).not.toHaveBeenCalled();
  });

  it('pular não conta como enviado', async () => {
    const f = create();
    await click(f, 'Pular');
    expect(api['markDelivery']).toHaveBeenCalledWith('p1', '11', true);
    expect(f.nativeElement.textContent).toContain('0 de 3 enviados');
  });
});
