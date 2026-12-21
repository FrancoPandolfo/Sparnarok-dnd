import { describe, it, expect, vi, afterEach } from 'vitest';
import { HubConnectionState } from '@microsoft/signalr';
import { ApiHttpError } from '../services/apiClient';
import {
  getLocalizedErrorMessage,
  isServerHubException,
  parseHubError,
} from './errorMessages';
import {
  safeLocalStorageGet,
  safeLocalStorageRemove,
  safeLocalStorageSet,
  resetStorageErrorThrottleForTests,
  STORAGE_ERROR_EVENT,
} from './safeStorage';
import { liveCombatHubService } from '../services/liveCombatHubService';
import { stashHubService } from '../services/stashHubService';

const mockT = (key: string, fallback?: string) => {
  const dict: Record<string, string> = {
    'errors.requestTimeout': 'The request timed out.',
    'errors.forbidden': 'You do not have permission.',
    'errors.notFound': 'Resource not found.',
    'errors.conflict': 'Conflict saving changes.',
    'errors.upstreamUnavailable': 'External service unavailable.',
    'errors.serverError': 'Internal server error.',
    'errors.networkError': 'Network error.',
    'errors.actionFailed': 'Operation failed.',
  };
  return dict[key] ?? fallback ?? key;
};

describe('errorMessages & safeStorage & SignalR onError resilience', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    (liveCombatHubService as any).connection = null;
    (liveCombatHubService as any).callbacks = null;
    (stashHubService as any).connection = null;
    (stashHubService as any).callbacks = null;
  });

  it('resolves ApiHttpError timeouts, status codes, correlationIds, and network TypeErrors', () => {
    const timeoutRes = getLocalizedErrorMessage(
      new ApiHttpError('timeout', 408, { errorCode: 'REQUEST_TIMEOUT' }),
      mockT
    );
    expect(timeoutRes.message).toBe('The request timed out.');
    expect(timeoutRes.errorCode).toBe('REQUEST_TIMEOUT');

    const serverRes = getLocalizedErrorMessage(
      new ApiHttpError('Fallback (HTTP 500)', 500, {
        errorCode: 'INTERNAL_ERROR',
        correlationId: 'corr-500-xyz',
      }),
      mockT
    );
    expect(serverRes.message).toBe('Internal server error.');
    expect(serverRes.correlationId).toBe('corr-500-xyz');

    const specificRes = getLocalizedErrorMessage(
      new ApiHttpError('Party with ID abc was not found.', 404, {
        correlationId: 'corr-404-1',
      }),
      mockT
    );
    expect(specificRes.message).toBe('Party with ID abc was not found.');
    expect(specificRes.correlationId).toBe('corr-404-1');

    const netRes = getLocalizedErrorMessage(new TypeError('Failed to fetch'), mockT);
    expect(netRes.message).toBe('Network error.');
  });

  it('parses SignalR HubException structured [CODE] messages cleanly', () => {
    const rawErr = new Error(
      "An unexpected error occurred invoking 'RemoveCombatant' on the server. HubException: [FORBIDDEN] Only the Dungeon Master can perform this combat action."
    );
    expect(isServerHubException(rawErr)).toBe(true);
    expect(parseHubError(rawErr)).toEqual({
      code: 'FORBIDDEN',
      message: 'Only the Dungeon Master can perform this combat action.',
    });

    const resolved = getLocalizedErrorMessage(rawErr, mockT);
    expect(resolved.message).toBe('Only the Dungeon Master can perform this combat action.');
    expect(resolved.errorCode).toBe('FORBIDDEN');
  });

  it('safeLocalStorage handles SecurityError and QuotaExceededError without throwing', () => {
    resetStorageErrorThrottleForTests();
    const onQuota = vi.fn();
    window.addEventListener(STORAGE_ERROR_EVENT, onQuota);

    vi.spyOn(Storage.prototype, 'setItem').mockImplementationOnce(() => {
      throw new DOMException('Quota exceeded', 'QuotaExceededError');
    });
    const setRes = safeLocalStorageSet('k', 'v');
    expect(setRes).toEqual({ ok: false, quotaExceeded: true });
    expect(onQuota).toHaveBeenCalledTimes(1);

    vi.spyOn(Storage.prototype, 'getItem').mockImplementationOnce(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    expect(safeLocalStorageGet('k')).toBeNull();

    vi.spyOn(Storage.prototype, 'removeItem').mockImplementationOnce(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    expect(safeLocalStorageRemove('k')).toBe(false);

    window.removeEventListener(STORAGE_ERROR_EVENT, onQuota);
  });

  it('liveCombatHubService invokes callbacks.onError and rethrows server HubException instead of silent fallback', async () => {
    const onError = vi.fn();
    const hubErr = new Error('HubException: [FORBIDDEN] Only DM');
    const fakeConn = {
      state: HubConnectionState.Connected,
      invoke: vi.fn().mockRejectedValue(hubErr),
    };
    (liveCombatHubService as any).connection = fakeConn;
    (liveCombatHubService as any).callbacks = { onError };

    await expect(
      liveCombatHubService.addQuickCombatant('party-1', {
        name: 'Goblin',
        maxHp: 7,
        armorClass: 15,
        isPlayerCharacter: false,
        isVisibleToPlayers: true,
        initiative: 12,
      })
    ).rejects.toThrow('HubException: [FORBIDDEN] Only DM');

    expect(onError).toHaveBeenCalledWith(hubErr);
  });

  it('stashHubService invokes callbacks.onError when JoinPartyGroup rejects on active connection', async () => {
    const onError = vi.fn();
    const hubErr = new Error('HubException: [FORBIDDEN] Stash denied');
    const fakeConn = {
      state: HubConnectionState.Connected,
      invoke: vi.fn().mockRejectedValue(hubErr),
    };
    (stashHubService as any).connection = fakeConn;
    (stashHubService as any).currentPartyId = 'party-old';

    await stashHubService.startConnection('party-new', { onError });

    expect(onError).toHaveBeenCalledWith(hubErr);
  });
});
