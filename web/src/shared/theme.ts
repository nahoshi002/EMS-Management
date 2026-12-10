import { theme as antdTheme, type ThemeConfig } from 'antd';

/**
 * Giao diện chung. Bộ màu chủ đề (chủ dự án 2026-12-06): xanh navy #1F4E79 (màu chính), đồng #BC6E45 (màu nhấn),
 * nền #FFFFFF ở chế độ sáng và #000000 ở chế độ tối.
 * - Nền tối: chữ/đường dẫn màu chính dùng sắc navy sáng hơn (#1F4E79 trên nền đen chỉ ~2,4:1, không đọc được);
 *   khối nền thương hiệu (menu trái, băng chào) vẫn dùng đúng #1F4E79.
 * - Thẻ nằm trên nền trang hơi xám (sáng) / đen tuyền (tối) để tách lớp; bề mặt thẻ là #FFFFFF ở chế độ sáng.
 * Chữ dùng font hệ thống có đủ dấu tiếng Việt (không tải font ngoài – mạng nội bộ bệnh viện).
 * Màu dùng trong style của component lấy qua biến CSS --ems-* (ThemeModeProvider đặt từ token đang dùng) thay vì mã màu cứng.
 */
export const BRAND = '#1F4E79';
export const ACCENT = '#BC6E45';
export const BRAND_DEEP = '#163A5B'; // cuối dải chuyển màu của menu trái / băng chào
const BRAND_ON_DARK = '#4F8CC9'; // màu chính trên nền tối (nút, ô chọn) – chữ trắng trên nền này vẫn đọc được
const LINK_ON_DARK = '#86B6E6';
const ACCENT_ON_DARK = '#D08A60';

const shared: ThemeConfig['token'] = {
  borderRadius: 10,
  borderRadiusSM: 6,
  borderRadiusLG: 14,
  fontFamily: '"Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif',
  fontSize: 14,
  motionDurationMid: '0.18s',
  motionDurationSlow: '0.24s',
  controlHeight: 34,
  wireframe: false,
};

const commonComponents = (dark: boolean): ThemeConfig['components'] => ({
  Layout: {
    // Nền tối: menu trái navy đậm (không đen tuyền – chủ dự án 2026-12-06), vẫn tách khỏi nền trang #000.
    siderBg: dark ? '#132b45' : BRAND,
    triggerBg: dark ? '#0c1d30' : BRAND_DEEP,
    headerHeight: 60,
    headerPadding: '0 24px',
    headerBg: dark ? '#000000' : '#ffffff',
    bodyBg: dark ? '#000000' : '#f4f6f9',
  },
  Menu: {
    darkItemBg: 'transparent',
    darkSubMenuItemBg: 'rgba(0,0,0,0.14)',
    // Nền tối: mục đang chọn nền xám trung tính + vạch đồng (bớt sắc xanh – chủ dự án 2026-12-06).
    darkItemSelectedBg: dark ? 'rgba(255,255,255,0.09)' : 'rgba(255,255,255,0.16)',
    darkItemSelectedColor: '#ffffff',
    darkItemHoverBg: 'rgba(255,255,255,0.08)',
    darkItemColor: 'rgba(255,255,255,0.74)',
    darkGroupTitleColor: 'rgba(255,255,255,0.5)',
    itemBorderRadius: 8,
    itemMarginInline: 10,
    itemHeight: 38,
    subMenuItemBorderRadius: 8,
  },
  Card: { headerFontSize: 15, headerFontSizeSM: 14, paddingLG: 20 },
  // Dòng bảng gọn (mặc định 16 px) để thấy nhiều dòng; ô biểu mẫu cách nhau 18 px thay vì 24.
  Table: dark
    ? { headerBg: '#111418', headerColor: 'rgba(255,255,255,0.72)', rowHoverBg: '#12171e', headerSplitColor: 'transparent', cellPaddingBlock: 10, cellPaddingInline: 12, borderColor: '#1d2229' }
    : { headerBg: '#f6f8fb', headerColor: '#3d4b5c', rowHoverBg: '#f1f5fa', headerSplitColor: 'transparent', cellPaddingBlock: 10, cellPaddingInline: 12, borderColor: '#edf0f4' },
  Form: { itemMarginBottom: 18, verticalLabelPadding: '0 0 6px' },
  Modal: { titleFontSize: 17 },
  Button: { contentFontSizeSM: 13, fontWeight: 500, primaryShadow: dark ? 'none' : '0 2px 6px rgba(31,78,121,0.22)' },
  Statistic: { contentFontSize: 26 },
  Descriptions: { labelBg: dark ? '#111418' : '#f6f8fb' },
  Segmented: { itemSelectedBg: dark ? '#1d2229' : '#ffffff' },
  Tabs: { inkBarColor: dark ? ACCENT_ON_DARK : ACCENT },
  Tag: { borderRadiusSM: 6 },
});

/** Bộ màu sáng (mặc định). */
export const emsTheme: ThemeConfig = {
  algorithm: antdTheme.defaultAlgorithm,
  token: {
    ...shared,
    colorPrimary: BRAND,
    colorInfo: BRAND,
    colorLink: BRAND,
    colorBgLayout: '#f4f6f9',
    colorBgContainer: '#ffffff',
    colorTextBase: '#000000',
    colorText: 'rgba(0,0,0,0.86)',
    colorBorderSecondary: '#e9edf2',
    boxShadowTertiary: '0 1px 2px rgba(16,24,40,0.04), 0 1px 3px rgba(16,24,40,0.06)',
    colorBgMask: 'rgba(15,23,33,0.5)', // lớp phủ hộp thoại (không làm mờ – xem global.css)
  },
  components: commonComponents(false),
};

/** Bộ màu tối: nền đen tuyền #000000, thẻ xám rất đậm để tách lớp. */
export const emsDarkTheme: ThemeConfig = {
  algorithm: antdTheme.darkAlgorithm,
  token: {
    ...shared,
    colorPrimary: BRAND_ON_DARK,
    colorInfo: '#7E8FA3', // hộp thông tin nền tối: xám xanh trung tính, bớt sắc xanh (2026-12-06)
    colorLink: LINK_ON_DARK,
    colorBgBase: '#000000',
    colorBgLayout: '#000000',
    colorBgContainer: '#0c0e11',
    colorBgElevated: '#15181d',
    colorTextBase: '#ffffff',
    colorBorderSecondary: '#1d2229',
    colorBorder: '#2a3039',
    colorBgMask: 'rgba(0,0,0,0.7)',
  },
  components: commonComponents(true),
};

export const themeFor = (dark: boolean): ThemeConfig => (dark ? emsDarkTheme : emsTheme);

/** Màu nhấn theo chế độ (biến CSS --ems-accent). */
export const accentFor = (dark: boolean) => (dark ? ACCENT_ON_DARK : ACCENT);

/**
 * Màu danh tính chuỗi biểu đồ (đã chạy kiểm tra bảng màu dataviz: dải sáng, độ bão hòa, phân biệt khi mù màu, tương phản nền).
 * #1F4E79 quá tối/xám cho vạch biểu đồ trên nền trắng → dùng bậc sáng hơn cùng sắc #2668A8.
 */
export const seriesFor = (dark: boolean): readonly [string, string] => [categoricalFor(dark)[0], categoricalFor(dark)[1]];

/**
 * Bảng màu danh tính 6 sắc (2026-12-06 – đa dạng biểu đồ, pha màu thương hiệu): đồng, xanh navy sáng, hồng, vàng, xanh ngọc, tím – CÙNG thứ tự
 * cho hai nền, bậc tối chọn riêng cho nền đen. Đã chạy validate_palette (dataviz) theo thứ tự này: sáng và tối đều qua dải sáng, độ bão hòa,
 * phân biệt khi mù màu (ΔE kề nhau ≥ 8), phân biệt mắt thường (≥ 15). Vàng nền sáng tương phản 2,98:1 → biểu đồ luôn in số/chú giải kèm.
 * Màu đồng đứng đầu (chuỗi đơn dùng màu đồng) để nền tối bớt sắc xanh.
 */
export const categoricalFor = (dark: boolean): readonly string[] =>
  dark ? ['#D08A60', '#5B9BD5', '#D86A8E', '#B88A1E', '#2FB3A0', '#A985D4'] : ['#BC6E45', '#2668A8', '#C2577A', '#B8901A', '#1E9C8C', '#8C5BB0'];
export const otherFor = (dark: boolean) => (dark ? '#5F6874' : '#A3ABB5');
