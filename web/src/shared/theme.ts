import type { ThemeConfig } from 'antd';

/**
 * Giao diện chung (rà soát giao diện 2026-11-22): một nơi đặt màu, chữ, bo góc thay cho style rải rác.
 * Màu chính giữ #1765ad (logo/favicon); menu trái xanh đậm cùng tông; nền trang xám xanh nhạt để thẻ trắng nổi rõ.
 * Chữ dùng font hệ thống có đủ dấu tiếng Việt (không tải font ngoài – mạng nội bộ bệnh viện).
 */
export const BRAND = '#1765ad';
export const SIDER_BG = '#0f2744';
const SIDER_SUB_BG = '#0b1f37';

export const emsTheme: ThemeConfig = {
  token: {
    colorPrimary: BRAND,
    colorInfo: BRAND,
    borderRadius: 8,
    borderRadiusSM: 6,
    colorBgLayout: '#f3f5f9',
    fontFamily: '"Segoe UI", system-ui, -apple-system, Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif',
    fontSize: 14,
  },
  components: {
    Layout: { siderBg: SIDER_BG, triggerBg: SIDER_SUB_BG, headerHeight: 56, headerPadding: '0 24px', headerBg: '#ffffff' },
    Menu: {
      darkItemBg: SIDER_BG,
      darkSubMenuItemBg: SIDER_SUB_BG,
      darkItemSelectedBg: BRAND,
      darkItemColor: 'rgba(255,255,255,0.78)',
      itemBorderRadius: 6,
      itemMarginInline: 8,
    },
    Card: { headerFontSize: 15, headerFontSizeSM: 14 },
    // Rà soát 2026-11-28: dòng bảng gọn hơn (mặc định 16 px) để thấy nhiều dòng; ô biểu mẫu cách nhau 18 px thay vì 24.
    Table: {
      headerBg: '#f7f9fc', headerColor: 'rgba(0,0,0,0.70)', rowHoverBg: '#f2f7fd', headerSplitColor: 'transparent',
      cellPaddingBlock: 10, cellPaddingInline: 12,
    },
    Form: { itemMarginBottom: 18, verticalLabelPadding: '0 0 6px' },
    Modal: { titleFontSize: 17 },
    Button: { contentFontSizeSM: 13 },
    Statistic: { contentFontSize: 26 },
    Descriptions: { labelBg: '#f7f9fc' },
  },
};
