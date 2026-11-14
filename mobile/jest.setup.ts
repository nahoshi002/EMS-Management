// Giả lập mô-đun gốc của Expo cho Jest (không có thiết bị): kho khóa trong bộ nhớ, vị trí, thông báo, thiết bị, UUID.
const mockMemory = new Map<string, string>();

jest.mock('expo-secure-store', () => ({
  getItemAsync: jest.fn(async (k: string) => mockMemory.get(k) ?? null),
  setItemAsync: jest.fn(async (k: string, v: string) => void mockMemory.set(k, v)),
  deleteItemAsync: jest.fn(async (k: string) => void mockMemory.delete(k)),
}));

jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  requestForegroundPermissionsAsync: jest.fn(async () => ({ granted: true, status: 'granted' })),
  getCurrentPositionAsync: jest.fn(async () => ({ coords: { latitude: 16.4675123, longitude: 107.5906456, accuracy: 12.4 }, mocked: false, timestamp: 0 })),
}));

jest.mock('expo-notifications', () => ({
  setNotificationHandler: jest.fn(),
  setNotificationChannelAsync: jest.fn(),
  getPermissionsAsync: jest.fn(async () => ({ granted: true })),
  requestPermissionsAsync: jest.fn(async () => ({ granted: true })),
  getExpoPushTokenAsync: jest.fn(async () => ({ type: 'expo', data: 'ExponentPushToken[test]' })),
  setBadgeCountAsync: jest.fn(async () => true),
  AndroidImportance: { HIGH: 4 },
}));

jest.mock('expo-device', () => ({ isDevice: false, modelName: 'Jest' }));

let mockUuid = 0;
jest.mock('expo-crypto', () => ({ randomUUID: jest.fn(() => `uuid-${++mockUuid}`) }));

beforeEach(() => mockMemory.clear());
