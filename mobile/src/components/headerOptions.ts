import { colors } from '@/lib/theme';

/** Thanh tiêu đề chung: nền xanh đậm (cùng màu menu bản web), chữ trắng, căn giữa. Hàm – đọc bảng màu hiện hành (nền tối 2026-12-06). */
export const headerOptions = () => ({
  headerStyle: { backgroundColor: colors.navy },
  headerTintColor: colors.onPrimary,
  headerTitleStyle: { fontWeight: '700' as const, fontSize: 17 },
  headerTitleAlign: 'center' as const,
  headerShadowVisible: false,
});
