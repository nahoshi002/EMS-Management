import { createElement, memo, useMemo } from 'react';
import { View } from 'react-native';
import { tx } from '@/i18n';
import { zoneMapHtml, type MapPosition, type MapZone } from '@/lib/zoneMap';

/**
 * Bản web xem thử (react-native-web): Google Maps trong iframe srcdoc (cùng nguồn với trang, API key giới hạn theo tên miền vẫn hợp lệ).
 * Trang chỉ dựng lại khi dữ liệu thật sự đổi (không phải mỗi lần vẽ).
 */
export const ZoneMapView = memo(function ZoneMapView({ apiKey, mapId, zones, position, height = 220 }: {
  apiKey: string; mapId: string | null; zones: MapZone[]; position: MapPosition | null; height?: number;
}) {
  const key = JSON.stringify([zones, position]);
  const html = useMemo(() => zoneMapHtml(apiKey, mapId, zones, position), [apiKey, mapId, key]); // khóa theo nội dung: zones/position mới mỗi lần vẽ nhưng cùng dữ liệu
  return (
    <View style={{ height, borderRadius: 12, overflow: 'hidden' }} testID="zone-map">
      {createElement('iframe', {
        title: tx.misc.mapTitle,
        srcDoc: html,
        style: { border: 0, width: '100%', height: '100%' },
      })}
    </View>
  );
});
