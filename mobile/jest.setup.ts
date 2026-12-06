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

// Tải/mở tệp văn bản: ghi lại lời gọi để kiểm tra (không có hệ thống tệp thật).
jest.mock('expo-file-system', () => {
  class MockDirectory {
    uri: string;
    exists = true;
    constructor(...parts: unknown[]) { this.uri = parts.map((p) => (typeof p === 'string' ? p : (p as { uri: string }).uri)).join('/'); }
    create() {}
    delete() { this.exists = false; }
  }
  class MockFile extends MockDirectory {
    static downloadFileAsync = jest.fn(async (_url: string, destination: MockFile) => destination);
    static canPreview = jest.fn(async () => true);
    static preview = jest.fn(async () => undefined);
  }
  return { Directory: MockDirectory, File: MockFile, Paths: { cache: { uri: 'file:///cache' } } };
});

jest.mock('expo-sharing', () => ({ isAvailableAsync: jest.fn(async () => true), shareAsync: jest.fn(async () => undefined) }));

// KT-01: đăng nhập OIDC qua trình duyệt hệ thống – giả lập expo-auth-session/expo-web-browser (từng test cấu hình kết quả).
jest.mock('expo-web-browser', () => ({
  maybeCompleteAuthSession: jest.fn(() => ({ type: 'failed' })),
  openAuthSessionAsync: jest.fn(async () => ({ type: 'success', url: 'emsnah://auth/logout' })),
}));

jest.mock('expo-auth-session', () => {
  class TokenError extends Error {
    code: string;
    constructor(params: { error: string; error_description?: string }) {
      super(params.error_description ?? params.error);
      this.code = params.error;
    }
  }
  return {
    AuthRequest: jest.fn(),
    ResponseType: { Code: 'code' },
    TokenError,
    makeRedirectUri: jest.fn(({ scheme, path }: { scheme: string; path: string }) => `${scheme}://${path}`),
    exchangeCodeAsync: jest.fn(),
    refreshAsync: jest.fn(),
  };
});

// Bản đồ Google trong WebView (2026-11-23): mô-đun gốc, không chạy trong Jest – thay bằng View rỗng.
jest.mock('react-native-webview', () => {
  const { View } = jest.requireActual('react-native');
  return { WebView: View };
});

// Camera (chấm công khuôn mặt – 2026-12-06): camera luôn sẵn sàng, đã cấp quyền; mỗi lần chụp trả một tệp ảnh khác nhau.
jest.mock('expo-camera', () => {
  const React = jest.requireActual('react');
  const { View } = jest.requireActual('react-native');
  let shot = 0;
  // Quét mã (xác thực CCCD – 2026-12-06): test gọi __scan(chuỗi) như camera vừa đọc được một mã QR; camera đã tắt quét (prop undefined) thì bỏ qua.
  let scanner: ((result: { data: string; type: string }) => void) | undefined;
  const CameraView = React.forwardRef((props: { onCameraReady?: () => void; onBarcodeScanned?: (r: { data: string; type: string }) => void }, ref: unknown) => {
    React.useImperativeHandle(ref, () => ({ takePictureAsync: jest.fn(async () => ({ uri: `file:///photo-${++shot}.jpg`, width: 640, height: 480 })) }));
    React.useEffect(() => props.onCameraReady?.(), []);
    scanner = props.onBarcodeScanned;
    return React.createElement(View, { testID: 'camera-view' });
  });
  const __scan = (data: string) => scanner?.({ data, type: 'qr' });
  return { CameraView, __scan, useCameraPermissions: () => [{ granted: true, canAskAgain: true, status: 'granted' }, jest.fn(), jest.fn()] };
});
