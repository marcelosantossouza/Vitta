import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { LoginResponse } from '../models/auth';
import { AuthService } from './auth.service';

export interface PasskeyDto {
  id: string;
  deviceName: string;
  createdAt: string;
  lastUsedAt: string | null;
}

interface Challenge {
  ticket: string;
  options: Record<string, unknown>;
}

const DEVICE_KEY = 'vitta.passkey';
const DISMISSED_KEY = 'vitta.passkey.closed';

/** A pessoa fechou a janela do rosto/digital (ou o tempo acabou): não é erro do sistema. */
export class PasskeyCancelled extends Error {}

/**
 * Entrar com rosto ou digital (passkey, #39). Quem confere o rosto ou a digital é o aparelho; o Vitta só recebe a
 * assinatura. A senha continua funcionando.
 */
@Injectable({ providedIn: 'root' })
export class PasskeyService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly baseUrl = `${inject(API_BASE_URL)}/auth/passkeys`;

  /** Este aparelho tem rosto, digital ou PIN configurado. */
  readonly available = signal(false);
  /** Ativado neste navegador: "usuário:id". */
  private readonly device = signal(read(DEVICE_KEY));
  private readonly dismissed = signal(!!read(DISMISSED_KEY));
  private readonly isPhone = /iPhone|iPad|iPod|Android/.test(navigator.userAgent) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1);

  /** Alguém já ativou neste navegador: o botão vem em destaque na entrada. */
  readonly remembered = computed(() => !!this.device());
  /** Ativado aqui para quem está logado. */
  readonly currentId = computed(() => {
    const [user, id] = (this.device() ?? '').split(':');
    return user && user === this.auth.currentUser()?.id ? id : null;
  });
  /** Convite no topo: só no celular, até ativar ou fechar. */
  readonly invite = computed(() =>
    this.isPhone && this.available() && !this.currentId() && !this.dismissed() && !this.auth.isSupport() && !this.auth.mustChangePassword());

  constructor() {
    const api = typeof PublicKeyCredential === 'undefined' ? undefined : PublicKeyCredential;
    void api?.isUserVerifyingPlatformAuthenticatorAvailable?.().then(ok => this.available.set(ok), () => undefined);
  }

  list(): Observable<PasskeyDto[]> {
    return this.http.get<PasskeyDto[]>(this.baseUrl);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  /** Remove o aviso deste navegador (o aparelho foi removido da conta). */
  forget(): void {
    this.device.set(null);
    write(DEVICE_KEY, null);
  }

  dismiss(): void {
    this.dismissed.set(true);
    write(DISMISSED_KEY, '1');
  }

  /** Ativa neste aparelho (já logado). */
  async enable(): Promise<void> {
    const { ticket, options } = await firstValueFrom(this.http.post<Challenge>(`${this.baseUrl}/options`, {}));
    const user = options['user'] as { id: string };
    const credential = await ask(() => navigator.credentials.create({
      publicKey: {
        ...options,
        challenge: decode(options['challenge'] as string),
        user: { ...user, id: decode(user.id) },
        excludeCredentials: descriptors(options['excludeCredentials']),
      } as unknown as PublicKeyCredentialCreationOptions,
    }));
    const response = credential.response as AuthenticatorAttestationResponse;
    const { id } = await firstValueFrom(this.http.post<{ id: string }>(this.baseUrl, {
      ticket, deviceName: deviceName(),
      credential: {
        ...common(credential),
        response: {
          attestationObject: encode(response.attestationObject), clientDataJSON: encode(response.clientDataJSON),
          transports: response.getTransports?.() ?? [],
        },
      },
    }));
    const mark = `${this.auth.currentUser()?.id}:${id}`;
    this.device.set(mark);
    write(DEVICE_KEY, mark);
  }

  /** Entra sem digitar e-mail nem senha. */
  async login(): Promise<void> {
    const { ticket, options } = await firstValueFrom(this.http.post<Challenge>(`${this.baseUrl}/login/options`, {}));
    const credential = await ask(() => navigator.credentials.get({
      publicKey: {
        ...options, challenge: decode(options['challenge'] as string), allowCredentials: descriptors(options['allowCredentials']),
      } as unknown as PublicKeyCredentialRequestOptions,
    }));
    const response = credential.response as AuthenticatorAssertionResponse;
    const session = await firstValueFrom(this.http.post<LoginResponse>(`${this.baseUrl}/login`, {
      ticket,
      credential: {
        ...common(credential),
        response: {
          authenticatorData: encode(response.authenticatorData), clientDataJSON: encode(response.clientDataJSON),
          signature: encode(response.signature), userHandle: response.userHandle ? encode(response.userHandle) : null,
        },
      },
    }));
    this.auth.enter(session);
  }
}

async function ask(call: () => Promise<Credential | null>): Promise<PublicKeyCredential> {
  try {
    const credential = await call();
    if (credential) return credential as PublicKeyCredential;
  } catch (e) {
    const name = (e as DOMException)?.name;
    if (name === 'InvalidStateError') throw new Error('Este aparelho já está ativado. Se não consegue entrar por ele, remova-o da lista e ative de novo.', { cause: e });
    if (name !== 'NotAllowedError' && name !== 'AbortError') throw new Error('Este navegador não conseguiu usar o rosto ou a digital. Use a senha.', { cause: e });
  }
  throw new PasskeyCancelled();
}

const common = (c: PublicKeyCredential) => ({ id: c.id, rawId: encode(c.rawId), type: c.type, clientExtensionResults: {}, extensions: {} });

const descriptors = (list: unknown) => ((list as { id: string }[] | undefined) ?? []).map(d => ({ ...d, id: decode(d.id) }));

function deviceName(): string {
  const ua = navigator.userAgent;
  if (/iPhone/.test(ua)) return 'iPhone';
  if (/iPad/.test(ua) || (/Macintosh/.test(ua) && navigator.maxTouchPoints > 1)) return 'iPad';
  return /Android/.test(ua) ? 'Celular Android' : /Macintosh/.test(ua) ? 'Mac' : /Windows/.test(ua) ? 'Computador Windows' : 'Aparelho';
}

function encode(data: ArrayBuffer): string {
  return btoa(String.fromCharCode(...new Uint8Array(data))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function decode(text: string): Uint8Array<ArrayBuffer> {
  return Uint8Array.from(atob(text.replace(/-/g, '+').replace(/_/g, '/')), c => c.charCodeAt(0));
}

function read(key: string): string | null {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

function write(key: string, value: string | null): void {
  try {
    if (value === null) localStorage.removeItem(key);
    else localStorage.setItem(key, value);
  } catch {
    /* navegador sem armazenamento */
  }
}
