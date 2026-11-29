import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { Text, View } from 'react-native';
import { SearchBox, ShowMore } from '@/components/ui';
import { vi } from '@/i18n/vi';
import { fold, usePullRefresh, useSearchList } from '@/lib/listSearch';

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

  it('tìm cả theo chữ hiển thị (options.text) – chuỗi tìm tính sẵn theo dữ liệu', async () => {
    const items = [{ id: 'a', status: 'Approved' }, { id: 'b', status: 'Pending' }];
    const label: Record<string, string> = { Approved: 'Đã duyệt', Pending: 'Chờ duyệt' };
    function Labelled() {
      const list = useSearchList(items, { text: (x) => label[x.status] });
      return (
        <View>
          <SearchBox testID="search" value={list.search} onChangeText={list.setSearch} />
          {list.visible.map((r) => <Text key={r.id}>{r.id}</Text>)}
        </View>
      );
    }
    await render(<Labelled />);
    await fireEvent.changeText(screen.getByTestId('search'), 'cho duyet');
    expect(screen.getAllByText(/^[ab]$/).map((t) => t.props.children)).toEqual(['b']);
  });

  it('kéo làm mới: vòng xoay chỉ trong lúc người dùng kéo, chạy mọi truy vấn', async () => {
    const done: (() => void)[] = [];
    const refetch = jest.fn(() => new Promise<void>((resolve) => done.push(resolve)));
    let state: ReturnType<typeof usePullRefresh> | null = null;
    function Pull() {
      state = usePullRefresh(refetch, refetch);
      return <Text>{state.refreshing ? 'on' : 'off'}</Text>;
    }
    await render(<Pull />);
    expect(screen.getByText('off')).toBeTruthy();
    await act(async () => state!.onRefresh());
    expect(screen.getByText('on')).toBeTruthy();
    expect(refetch).toHaveBeenCalledTimes(2);
    await act(async () => done.forEach((d) => d()));
    expect(screen.getByText('off')).toBeTruthy();
  });
});
