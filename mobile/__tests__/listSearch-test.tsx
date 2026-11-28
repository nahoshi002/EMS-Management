import { fireEvent, render, screen } from '@testing-library/react-native';
import { Text, View } from 'react-native';
import { SearchBox, ShowMore } from '@/components/ui';
import { vi } from '@/i18n/vi';
import { fold, useSearchList } from '@/lib/listSearch';

/** Tìm + "Xem thêm" đồng nhất cho mọi danh sách trên app (2026-11-28). */
describe('listSearch', () => {
  it('bỏ dấu tiếng Việt', () => {
    expect(fold('Nguyễn Đức Ánh')).toBe('nguyen duc anh');
  });

  const rows = Array.from({ length: 25 }, (_, i) => ({ id: String(i), name: i === 17 ? 'Nghỉ ốm Đặng' : `Đơn ${i}`, nested: { code: `M${i}` } }));

  function List() {
    const list = useSearchList(rows);
    return (
      <View>
        <SearchBox testID="search" value={list.search} onChangeText={list.setSearch} count={{ shown: list.total, total: list.all }} />
        {list.visible.map((r) => <Text key={r.id}>{r.name}</Text>)}
        <ShowMore testID="more" remaining={list.remaining} onPress={list.more} />
      </View>
    );
  }

  it('hiện 10 mục, "Xem thêm" thêm 10 mục, tìm không dấu và theo trường lồng', async () => {
    await render(<List />);
    expect(screen.getAllByText(/^Đơn |^Nghỉ/)).toHaveLength(10);
    expect(screen.getByText(vi.common.showMore(15))).toBeTruthy();
    await fireEvent.press(screen.getByTestId('more'));
    expect(screen.getAllByText(/^Đơn |^Nghỉ/)).toHaveLength(20);

    await fireEvent.changeText(screen.getByTestId('search'), 'nghi om dang');
    expect(screen.getAllByText(/^Đơn |^Nghỉ/)).toHaveLength(1);
    expect(screen.getByText(vi.common.matches(1, 25))).toBeTruthy();
    expect(screen.queryByTestId('more')).toBeNull();

    await fireEvent.changeText(screen.getByTestId('search'), 'm3');
    expect(screen.getAllByText(/^Đơn /).map((t) => t.props.children)).toEqual(['Đơn 3']);
  });
});
