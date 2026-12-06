import { colors } from '@/lib/theme';

/** Thanh tiêu đề chung: nền navy #1F4E79 (nền tối: đen, viền dưới mảnh), chữ trắng, căn giữa. Hàm – đọc bảng màu hiện hành. */
export const headerOptions = () => ({
  headerStyle: { backgroundColor: colors.navy },
  headerTintColor: colors.onPrimary,
  headerTitleStyle: { fontWeight: '700' as const, fontSize: 17 },
  headerTitleAlign: 'center' as const,
  headerShadowVisible: false,
});
