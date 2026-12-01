const mockStore: Record<string, { username: string; password: string } | undefined> = {};
let mockFail: Error | null = null;

jest.mock('react-native-keychain', () => ({
  ACCESS_CONTROL: { BIOMETRY_ANY_OR_DEVICE_PASSCODE: 'BiometryAnyOrDevicePasscode' },
  ACCESSIBLE: { WHEN_UNLOCKED_THIS_DEVICE_ONLY: 'AccessibleWhenUnlockedThisDeviceOnly' },
  hasGenericPassword: jest.fn(async ({ service }) => Boolean(mockStore[service])),
  setGenericPassword: jest.fn(async (username, password, { service }) => {
    if (mockFail) {
      const e = mockFail;
      mockFail = null;
      throw e;
    }
    mockStore[service] = { username, password };
    return { service, storage: 'KeystoreAESGCM' };
  }),
  getGenericPassword: jest.fn(async ({ service }) => {
    if (mockFail) {
      const e = mockFail;
      mockFail = null;
      throw e;
    }
    return mockStore[service] ? { service, ...mockStore[service] } : false;
  }),
}));

import * as Keychain from 'react-native-keychain';
import { classifyError, isSetUp, messageFor, SERVICE, setUp, unlock } from '../src/security/phoneLock';

beforeEach(() => {
  delete mockStore[SERVICE];
  mockFail = null;
  jest.clearAllMocks();
});

test('a new phone is not set up, and unlock says so', async () => {
  expect(await isSetUp()).toBe(false);
  expect(await unlock()).toBe('not-set-up');
});

test('set-up stores the marker behind the phone lock, on this device only', async () => {
  expect(await setUp('marker')).toBe('unlocked');
  expect(Keychain.setGenericPassword).toHaveBeenCalledWith('memories', 'marker', {
    service: SERVICE,
    accessControl: 'BiometryAnyOrDevicePasscode',
    accessible: 'AccessibleWhenUnlockedThisDeviceOnly',
  });
  expect(await isSetUp()).toBe(true);
});

test('unlock asks Android for the phone lock', async () => {
  await setUp('marker');
  expect(await unlock()).toBe('unlocked');
  const opts = (Keychain.getGenericPassword as jest.Mock).mock.calls[0][0];
  expect(opts.service).toBe(SERVICE);
  expect(opts.authenticationPrompt.title).toBe('Unlock Memories');
});

test('a cancelled prompt is reported as cancelled, not as a failure', async () => {
  await setUp('marker');
  mockFail = new Error('User canceled the operation');
  expect(await unlock()).toBe('cancelled');
});

test('a phone without a screen lock gets a clear message', async () => {
  mockFail = new Error('No secure lock screen set up');
  const r = await setUp('marker');
  expect(r).toBe('no-screen-lock');
  expect(messageFor(r)).toMatch(/screen lock/);
});

test('other errors are failures', () => {
  expect(classifyError(new Error('Keystore exploded'))).toBe('failed');
  expect(classifyError('weird')).toBe('failed');
  expect(messageFor('unlocked')).toBe('');
});
