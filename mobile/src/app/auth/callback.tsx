import { Redirect } from 'expo-router';
import * as WebBrowser from 'expo-web-browser';

/**
 * KT-01: máy chủ đăng nhập chuyển về emsnah://auth/callback (bản web: /auth/callback trong cửa sổ bật lên).
 * Phiên trình duyệt của expo-auth-session đã nhận mã; trang này chỉ đóng cửa sổ bật lên (web) hoặc đưa về trang đầu nếu hệ điều hành mở app bằng liên kết.
 */
WebBrowser.maybeCompleteAuthSession();

export default function AuthCallback() {
  return <Redirect href="/" />;
}
