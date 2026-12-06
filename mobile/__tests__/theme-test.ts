import { colors, darkPalette, lightPalette, setThemeMode, themedStyles, toThemeMode } from '@/lib/theme';

/** Nền tối (2026-12-06): đổi chế độ thay bảng màu dùng chung; style tạo bằng themedStyles tính lại theo bảng màu mới. */
const styles = themedStyles(() => ({ page: { backgroundColor: colors.background }, text: { color: colors.text } }));

afterAll(() => setThemeMode('light'));

it('Sáng/Tối đổi bảng màu và style tính lại', async () => {
  await setThemeMode('light');
  expect(colors.background).toBe(lightPalette.background);
  expect(styles.page.backgroundColor).toBe(lightPalette.background);

  await setThemeMode('dark');
  expect(colors.background).toBe(darkPalette.background);
  expect(styles.page.backgroundColor).toBe(darkPalette.background);
  expect(styles.text.color).toBe(darkPalette.text);
  expect({ ...styles }.page.backgroundColor).toBe(darkPalette.background); // trải ra như đối tượng thường

  await setThemeMode('light');
  expect(styles.page.backgroundColor).toBe(lightPalette.background);
});

it('giá trị lạ từ máy chủ → theo máy', () => {
  expect(toThemeMode('dark')).toBe('dark');
  expect(toThemeMode('light')).toBe('light');
  expect(toThemeMode('system')).toBe('system');
  expect(toThemeMode('blue')).toBe('system');
  expect(toThemeMode(null)).toBe('system');
});

it('bảng màu tối có đủ mọi màu của bảng sáng', () => {
  expect(Object.keys(darkPalette).sort()).toEqual(Object.keys(lightPalette).sort());
});
