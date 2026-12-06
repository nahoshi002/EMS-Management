import { theme as antdTheme, type ThemeConfig } from 'antd';

/**
 * Giao diện chung (rà soát giao diện 2026-11-22): một nơi đặt màu, chữ, bo góc thay cho style rải rác.
 * Màu chính giữ #1765ad (logo/favicon); menu trái xanh đậm cùng tông; nền trang xám xanh nhạt để thẻ trắng nổi rõ.
 * Chữ dùng font hệ thống có đủ dấu tiếng Việt (không tải font ngoài – mạng nội bộ bệnh viện).
 * 2026-12-06 (chủ dự án: thêm nền tối): hai bộ màu sáng/tối cùng cấu trúc; màu dùng trong style của component lấy qua biến CSS --ems-*
 * (ThemeModeProvider đặt từ token đang dùng) thay vì viết mã màu cứng.
 */
export const BRAND = '#1765ad';
const BRAND_DARK = '#3a8bd6'; // sáng hơn để đủ tương phản trên nền tối
export const SIDER_BG = '#0f2744';
const SIDER_SUB_BG = '#0b1f37';

const shared: ThemeConfig['token'] = {
  borderRadius: 8,
  borderRadiusSM: 6,
  fontFamily: '"Segoe UI", system-ui, -apple-system, Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif',
  fontSize: 14,
};

const commonComponents = (dark: boolean): ThemeConfig['components'] => ({
  Layout: {
    siderBg: dark ? '#0b1626' : SIDER_BG,
    triggerBg: dark ? '#08111d' : SIDER_SUB_BG,
    headerHeight: 56,
    headerPadding: '0 24px',
    ...(dark ? {} : { headerBg: '#ffffff' }),
  },
  Menu: {
    darkItemBg: dark ? '#0b1626' : SIDER_BG,
    darkSubMenuItemBg: dark ? '#08111d' : SIDER_SUB_BG,
    darkItemSelectedBg: dark ? BRAND_DARK : BRAND,
    darkItemColor: 'rgba(255,255,255,0.78)',
    itemBorderRadius: 6,
    itemMarginInline: 8,
  },
  Card: { headerFontSize: 15, headerFontSizeSM: 14 },
  // Rà soát 2026-11-28: dòng bảng gọn hơn (mặc định 16 px) để thấy nhiều dòng; ô biểu mẫu cách nhau 18 px thay vì 24.
  Table: dark
    ? { headerBg: '#1a2230', headerColor: 'rgba(255,255,255,0.78)', rowHoverBg: '#18243a', headerSplitColor: 'transparent', cellPaddingBlock: 10, cellPaddingInline: 12 }
    : { headerBg: '#f7f9fc', headerColor: 'rgba(0,0,0,0.70)', rowHoverBg: '#f2f7fd', headerSplitColor: 'transparent', cellPaddingBlock: 10, cellPaddingInline: 12 },
  Form: { itemMarginBottom: 18, verticalLabelPadding: '0 0 6px' },
  Modal: { titleFontSize: 17 },
  Button: { contentFontSizeSM: 13 },
  Statistic: { contentFontSize: 26 },
  Descriptions: { labelBg: dark ? '#1a2230' : '#f7f9fc' },
});

/** Bộ màu sáng (mặc định). */
export const emsTheme: ThemeConfig = {
  algorithm: antdTheme.defaultAlgorithm,
  token: { ...shared, colorPrimary: BRAND, colorInfo: BRAND, colorBgLayout: '#f3f5f9' },
  components: commonComponents(false),
};

/** Bộ màu tối (2026-12-06). */
export const emsDarkTheme: ThemeConfig = {
  algorithm: antdTheme.darkAlgorithm,
  token: { ...shared, colorPrimary: BRAND_DARK, colorInfo: BRAND_DARK, colorBgLayout: '#0d131c', colorBgContainer: '#151c27', colorBgElevated: '#1b2331' },
  components: commonComponents(true),
};

export const themeFor = (dark: boolean): ThemeConfig => (dark ? emsDarkTheme : emsTheme);
