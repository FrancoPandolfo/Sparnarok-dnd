import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { apiClient, ApiHttpError, fetchWithTimeout, parseApiError } from './apiClient';
import { resetStorageErrorThrottleForTests, STORAGE_ERROR_EVENT } from '../utils/safeStorage';

describe('apiClient offline storage & HTTP regression tests', () => {
  beforeEach(() => {
    window.localStorage.clear();
    vi.restoreAllMocks();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('getCreatures accepts a valid empty array [] from backend without falling back to mocks', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify([]), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    );

    const creatures = await apiClient.getCreatures();
    expect(creatures).toEqual([]);
  });

  it('deleteStashItem removes the item from sparnarok_stash_<partyId> in offline fallback', async () => {
    const partyId = 'party-stash-test-1';
    const storageKey = `sparnarok_stash_${partyId}`;
    window.localStorage.setItem(
      storageKey,
      JSON.stringify([
        { id: 'item-keep', partyId, name: 'Rope', quantity: 1, weight: 10 },
        { id: 'item-del', partyId, name: 'Torch', quantity: 2, weight: 1 },
      ])
    );

    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new TypeError('Failed to fetch'));

    await apiClient.deleteStashItem(partyId, 'item-del');

    const persisted = JSON.parse(window.localStorage.getItem(storageKey) || '[]');
    expect(persisted).toHaveLength(1);
    expect(persisted[0].id).toBe('item-keep');
  });

  it('deleteParty persists removal to localStorage sparnarok_parties in offline fallback', async () => {
    const partyA = {
      id: 'party-del-a',
      name: 'Party A',
      ownerUserId: 'u1',
      createdAt: new Date().toISOString(),
      members: [],
    };
    const partyB = {
      id: 'party-del-b',
      name: 'Party B',
      ownerUserId: 'u1',
      createdAt: new Date().toISOString(),
      members: [],
    };
    window.localStorage.setItem('sparnarok_parties', JSON.stringify([partyA, partyB]));

    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new TypeError('Failed to fetch'));

    await apiClient.deleteParty('party-del-a');

    const persisted = JSON.parse(window.localStorage.getItem('sparnarok_parties') || '[]');
    expect(persisted.some((p: { id: string }) => p.id === 'party-del-a')).toBe(false);
  });

  it('joinPartyByToken throws ApiHttpError 404 when no matching party exists in offline fallback', async () => {
    window.localStorage.setItem('sparnarok_parties', JSON.stringify([]));
    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new TypeError('Failed to fetch'));

    await expect(
      apiClient.joinPartyByToken('non-existent-token', {
        role: 'Player',
        inGameName: 'Aragorn',
      })
    ).rejects.toMatchObject({
      name: 'ApiHttpError',
      status: 404,
    });
  });

  it('createSessionNote tolerates corrupted localStorage JSON when backend succeeds', async () => {
    const partyId = 'party-notes-corrupt';
    window.localStorage.setItem(`sparnarok_session_notes_${partyId}`, '{corrupted-json');

    const serverNote = {
      id: 'note-1',
      partyId,
      title: 'Session 1',
      content: 'Entered the dungeon.',
      createdAtUtc: new Date().toISOString(),
      updatedAtUtc: new Date().toISOString(),
    };

    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify(serverNote), {
        status: 201,
        headers: { 'Content-Type': 'application/json' },
      })
    );

    const result = await apiClient.createSessionNote(partyId, {
      title: 'Session 1',
      content: 'Entered the dungeon.',
    });

    expect(result.id).toBe('note-1');
    const saved = JSON.parse(window.localStorage.getItem(`sparnarok_session_notes_${partyId}`) || '[]');
    expect(saved).toHaveLength(1);
    expect(saved[0].id).toBe('note-1');
  });

  it('loginConventional rethrows ApiHttpError on 401 instead of falling back offline', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify({ message: 'Invalid credentials' }), {
        status: 401,
        headers: { 'Content-Type': 'application/json' },
      })
    );

    await expect(
      apiClient.loginConventional({ email: 'user@example.com', password: 'wrong-pass' })
    ).rejects.toBeInstanceOf(ApiHttpError);
  });

  it('parseApiError extracts RFC 7807 ProblemDetails detail, correlationId, errorCode, and validation errors', async () => {
    const response = new Response(
      JSON.stringify({
        title: 'Invalid request',
        detail: 'El correo no es válido.',
        status: 400,
        errorCode: 'BAD_REQUEST',
        correlationId: 'corr-400-abc',
        errors: { Email: ['Invalid email format'] },
      }),
      {
        status: 400,
        headers: { 'Content-Type': 'application/problem+json' },
      }
    );

    const parsed = await parseApiError(response, 'Fallback');
    expect(parsed).toBeInstanceOf(ApiHttpError);
    expect(parsed.status).toBe(400);
    expect(parsed.message).toBe('El correo no es válido.');
    expect(parsed.errorCode).toBe('BAD_REQUEST');
    expect(parsed.correlationId).toBe('corr-400-abc');
    expect(parsed.validationErrors).toEqual({ Email: ['Invalid email format'] });
  });

  it('does not treat HTTP 502 Bad Gateway HTML proxy error as offline local mode', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response('<html>502 Bad Gateway</html>', {
        status: 502,
        headers: { 'Content-Type': 'text/html' },
      })
    );

    await expect(apiClient.deleteParty('party-502')).rejects.toMatchObject({
      name: 'ApiHttpError',
      status: 502,
    });
  });

  it('invokes onUnauthorized global listener when a protected endpoint returns 401 with active token', async () => {
    const listener = vi.fn();
    const unsubscribe = apiClient.onUnauthorized(listener);
    apiClient.setAuthToken('expired-jwt-token');

    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify({ title: 'Unauthorized', status: 401 }), {
        status: 401,
        headers: { 'Content-Type': 'application/problem+json' },
      })
    );

    await expect(apiClient.deleteParty('party-401')).rejects.toMatchObject({
      status: 401,
    });
    expect(listener).toHaveBeenCalledTimes(1);

    unsubscribe();
    apiClient.setAuthToken(null);
  });

  it('fetchWithTimeout throws ApiHttpError 408 REQUEST_TIMEOUT when request exceeds timeout', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementationOnce((_input, init) => {
      return new Promise((_resolve, reject) => {
        init?.signal?.addEventListener('abort', () => {
          const abortErr = new DOMException('Aborted', 'AbortError');
          reject(abortErr);
        });
      });
    });

    await expect(fetchWithTimeout('/api/v1/slow', undefined, 25)).rejects.toMatchObject({
      name: 'ApiHttpError',
      status: 408,
      errorCode: 'REQUEST_TIMEOUT',
    });
  });

  it('setPassword and linkGoogle throw enriched ApiHttpError with correlationId and trigger 401 listener on expired JWT', async () => {
    const listener = vi.fn();
    const unsubscribe = apiClient.onUnauthorized(listener);
    apiClient.setAuthToken('active-token');

    // 400 validation problem preserves correlationId & validationErrors
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          title: 'Validation error',
          status: 400,
          correlationId: 'corr-pw-400',
          errors: { NewPassword: ['Password cannot exceed 128 characters.'] },
        }),
        { status: 400, headers: { 'Content-Type': 'application/problem+json' } }
      )
    );

    await expect(apiClient.setPassword({ newPassword: 'x'.repeat(130) })).rejects.toMatchObject({
      name: 'ApiHttpError',
      status: 400,
      correlationId: 'corr-pw-400',
    });

    // 401 with empty body (expired JWT from auth middleware) triggers onUnauthorized
    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response('', { status: 401 })
    );

    await expect(apiClient.linkGoogle('bad-token')).rejects.toBeInstanceOf(ApiHttpError);
    expect(listener).toHaveBeenCalledTimes(1);

    unsubscribe();
    apiClient.setAuthToken(null);
  });

  it('protected GET endpoint (getParties) returning 401 triggers global onUnauthorized listener', async () => {
    const listener = vi.fn();
    const unsubscribe = apiClient.onUnauthorized(listener);
    apiClient.setAuthToken('expired-get-token');

    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response('', { status: 401 })
    );

    await apiClient.getParties();
    expect(listener).toHaveBeenCalledTimes(1);

    unsubscribe();
    apiClient.setAuthToken(null);
  });

  it('tolerates localStorage QuotaExceededError during offline party creation and emits storage error event', async () => {
    resetStorageErrorThrottleForTests();
    const storageEventListener = vi.fn();
    window.addEventListener(STORAGE_ERROR_EVENT, storageEventListener);

    vi.spyOn(globalThis, 'fetch').mockRejectedValueOnce(new TypeError('Failed to fetch'));
    const quotaError = new DOMException('Quota exceeded', 'QuotaExceededError');
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw quotaError;
    });

    const created = await apiClient.createParty({ name: 'Quota Party', memberCreatureIds: [] });
    expect(created.name).toBe('Quota Party');
    expect(storageEventListener).toHaveBeenCalledTimes(1);

    window.removeEventListener(STORAGE_ERROR_EVENT, storageEventListener);
  });

  it('getMcpEndpointUrl resolves backend origin from VITE_API_URL and falls back to window.location.origin', () => {
    vi.stubEnv('VITE_API_URL', 'https://sparnarok-dnd.onrender.com/api/v1/');
    expect(apiClient.getMcpEndpointUrl()).toBe('https://sparnarok-dnd.onrender.com/mcp');

    vi.stubEnv('VITE_API_URL', 'http://not a valid url');
    expect(apiClient.getMcpEndpointUrl()).toBe(`${window.location.origin}/mcp`);

    vi.stubEnv('VITE_API_URL', '');
    vi.stubEnv('VITE_API_BASE_URL', '');
    expect(apiClient.getMcpEndpointUrl()).toBe(`${window.location.origin}/mcp`);

    vi.unstubAllEnvs();
  });
});
