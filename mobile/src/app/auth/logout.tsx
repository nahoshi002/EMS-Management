import { Redirect } from 'expo-router';
import * as WebBrowser from 'expo-web-browser';

/** KT-01: máy chủ chuyển về đây sau khi đăng xuất (post_logout_redirect_uri) – đóng phiên trình duyệt, về trang đầu. */
WebBrowser.maybeCompleteAuthSession();

export default function AuthLogout() {
  return <Redirect href="/" />;
}
