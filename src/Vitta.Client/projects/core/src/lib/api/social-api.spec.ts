import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { channelsOfNetwork, isEditablePost } from '../models/social';
import { SocialApi } from './social-api';

describe('SocialApi', () => {
  let api: SocialApi;
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(SocialApi);
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => controller.verify());

  it('lista os posts do período', () => {
    api.getPosts('2026-12-01T00:00:00.000Z', '2027-01-01T00:00:00.000Z').subscribe();
    const req = controller.expectOne(r => r.url === '/api/social/posts' && r.params.get('from') === '2026-12-01T00:00:00.000Z');
    expect(req.request.params.get('to')).toBe('2027-01-01T00:00:00.000Z');
    req.flush([]);
  });

  it('gera rascunhos com a IA e devolve os ids', () => {
    let ids: string[] = [];
    api.generate(null, 14).subscribe(r => (ids = r));
    const req = controller.expectOne('/api/social/posts/generate');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ from: null, days: 14 });
    req.flush(['a', 'b']);
    expect(ids).toEqual(['a', 'b']);
  });

  it('pede a URL de login da rede com a página de volta', () => {
    let url = '';
    api.connect('Meta', 'http://localhost:4300/configuracoes').subscribe(r => (url = r.authorizeUrl));
    const req = controller.expectOne('/api/social/accounts/Meta/connect');
    expect(req.request.body).toEqual({ returnUrl: 'http://localhost:4300/configuracoes' });
    req.flush({ authorizeUrl: 'https://facebook.com/dialog' });
    expect(url).toBe('https://facebook.com/dialog');
  });

  it('baixa a arte e a prévia como imagem', () => {
    api.art('p1', 'Feed').subscribe();
    api.previewArt('Título', null, 'Vida', 'Google').subscribe();
    const art = controller.expectOne('/api/social/posts/p1/art/Feed');
    expect(art.request.responseType).toBe('blob');
    const preview = controller.expectOne('/api/social/art/preview');
    expect(preview.request.body).toEqual({ headline: 'Título', subtitle: null, topicLabel: 'Vida', variant: 'Google', postId: null });
    art.flush(new Blob());
    preview.flush(new Blob());
  });

  it('busca, troca e tira a foto do post', () => {
    api.searchPhotos('p1', null).subscribe();
    const suggested = controller.expectOne(r => r.url === '/api/social/photos');
    expect(suggested.request.params.get('postId')).toBe('p1');
    expect(suggested.request.params.has('q')).toBe(false);
    suggested.flush({ enabled: true, query: 'family park', page: 1, photos: [] });

    api.searchPhotos(null, 'família', 2).subscribe();
    const typed = controller.expectOne(r => r.url === '/api/social/photos');
    expect(typed.request.params.get('q')).toBe('família');
    expect(typed.request.params.get('page')).toBe('2');
    typed.flush({ enabled: true, query: 'família', page: 2, photos: [] });

    api.setPhoto('p1', 'pexels:5').subscribe();
    const set = controller.expectOne('/api/social/posts/p1/photo');
    expect(set.request.method).toBe('PUT');
    expect(set.request.body).toEqual({ photoRef: 'pexels:5' });
    set.flush(null);

    api.removePhoto('p1').subscribe();
    expect(controller.expectOne('/api/social/posts/p1/photo').request.method).toBe('DELETE');
  });

  it('ações do post usam POST no id', () => {
    for (const action of ['approve', 'unapprove', 'discard', 'retry'] as const) {
      api[action]('p1').subscribe();
      const req = controller.expectOne(`/api/social/posts/p1/${action}`);
      expect(req.request.method).toBe('POST');
      req.flush(null);
    }
  });
});

describe('social helpers', () => {
  it('mapeia rede para canais e diz quando o post pode ser editado', () => {
    expect(channelsOfNetwork('Meta')).toEqual(['Facebook', 'Instagram']);
    expect(channelsOfNetwork('Google')).toEqual(['GoogleBusiness']);
    expect(isEditablePost('Draft')).toBe(true);
    expect(isEditablePost('Published')).toBe(false);
  });
});
