import { distanceMeters, nearestZone, zoneMapHtml, zoneMapPositionScript } from '@/lib/zoneMap';

// Bản đồ vùng chấm công (Google Maps – 2026-11-23): báo trước trong/ngoài vùng (máy chủ vẫn quyết định), trang HTML nhúng an toàn.
const zones = [
  { name: 'Cổng chính', latitude: 16.0471, longitude: 108.2068, radiusMeters: 200 },
  { name: 'Khu B', latitude: 16.0600, longitude: 108.2100, radiusMeters: 100 },
];

test('khoảng cách haversine và vùng gần nhất', () => {
  expect(distanceMeters(zones[0], zones[0])).toBe(0);
  const d = distanceMeters({ latitude: 16.0471, longitude: 108.2068 }, { latitude: 16.0481, longitude: 108.2068 }); // ~0,001 độ vĩ ≈ 111 m
  expect(d).toBeGreaterThan(105);
  expect(d).toBeLessThan(117);
  expect(nearestZone({ latitude: 16.0475, longitude: 108.2068, accuracy: 10 }, zones)).toMatchObject({ zone: { name: 'Cổng chính' }, inside: true });
  const far = nearestZone({ latitude: 16.0700, longitude: 108.2100, accuracy: null }, zones)!;
  expect(far.zone.name).toBe('Khu B');
  expect(far.inside).toBe(false);
  expect(nearestZone({ latitude: 0, longitude: 0, accuracy: null }, [])).toBeNull();
});

test('trang bản đồ nhúng dữ liệu an toàn (không đóng thẻ script sớm)', () => {
  const html = zoneMapHtml('KEY&1', null, [{ name: '</script><b>x', latitude: 1, longitude: 2, radiusMeters: 50 }], null);
  expect(html).not.toContain('</script><b>');
  expect(html).toContain('key=KEY%261');
  expect(html).toContain('maps.googleapis.com/maps/api/js');
});

test('vị trí mới gửi vào trang đang mở qua setMe (không dựng lại bản đồ), dữ liệu nhúng an toàn', () => {
  const html = zoneMapHtml('K', null, [], null);
  expect(html).toContain('window.setMe=function');
  const js = zoneMapPositionScript({ latitude: 1, longitude: 2, accuracy: 5 });
  expect(js).toBe('window.setMe&&window.setMe({"latitude":1,"longitude":2,"accuracy":5});true;');
  expect(zoneMapPositionScript(null)).toContain('window.setMe(null)');
});
