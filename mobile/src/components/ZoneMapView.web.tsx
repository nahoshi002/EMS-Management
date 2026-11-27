import { createElement } from 'react';
import { View } from 'react-native';
import { zoneMapHtml, type MapPosition, type MapZone } from '@/lib/zoneMap';

/** Bản web xem thử (react-native-web): Google Maps trong iframe srcdoc (cùng nguồn với trang, API key giới hạn theo tên miền vẫn hợp lệ). */
export function ZoneMapView({ apiKey, mapId, zones, position, height = 220 }: {
  apiKey: string; mapId: string | null; zones: MapZone[]; position: MapPosition | null; height?: number;
}) {
  return (
    <View style={{ height, borderRadius: 12, overflow: 'hidden' }} testID="zone-map">
      {createElement('iframe', {
        title: 'Bản đồ vùng chấm công',
        srcDoc: zoneMapHtml(apiKey, mapId, zones, position),
        style: { border: 0, width: '100%', height: '100%' },
      })}
    </View>
  );
}
