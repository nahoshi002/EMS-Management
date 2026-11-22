import { colors } from './ui';

/** Thanh tiêu đề chung: nền xanh đậm (cùng màu menu bản web), chữ trắng, căn giữa. */
export const headerOptions = {
  headerStyle: { backgroundColor: colors.navy },
  headerTintColor: '#ffffff',
  headerTitleStyle: { fontWeight: '700' as const, fontSize: 17 },
  headerTitleAlign: 'center' as const,
  headerShadowVisible: false,
};
