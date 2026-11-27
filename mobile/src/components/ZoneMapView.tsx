import { View } from 'react-native';
import { WebView } from 'react-native-webview';
import { currentServer } from '@/api/client';
import { zoneMapHtml, type MapPosition, type MapZone } from '@/lib/zoneMap';

/**
 * Google Maps trong WebView (iPhone/Android). baseUrl = địa chỉ máy chủ EMS để API key giới hạn theo tên miền EMS vẫn được chấp nhận.
 */
export function ZoneMapView({ apiKey, mapId, zones, position, height = 220 }: {
  apiKey: string; mapId: string | null; zones: MapZone[]; position: MapPosition | null; height?: number;
}) {
  return (
    <View style={{ height, borderRadius: 12, overflow: 'hidden' }} testID="zone-map">
      <WebView originWhitelist={['*']} source={{ html: zoneMapHtml(apiKey, mapId, zones, position), baseUrl: currentServer() || undefined }}
        javaScriptEnabled scrollEnabled={false} />
    </View>
  );
}
