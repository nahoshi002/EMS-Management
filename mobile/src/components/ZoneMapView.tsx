import { memo, useEffect, useMemo, useRef, type ComponentRef } from 'react';
import { View } from 'react-native';
import { WebView } from 'react-native-webview';
import { currentServer } from '@/api/client';
import { zoneMapHtml, zoneMapPositionScript, type MapPosition, type MapZone } from '@/lib/zoneMap';

/**
 * Google Maps trong WebView (iPhone/Android). baseUrl = địa chỉ máy chủ EMS để API key giới hạn theo tên miền EMS vẫn được chấp nhận.
 * Trang chỉ dựng lại khi key / vùng đổi; vị trí mới gửi vào trang đang mở (tối ưu 2026-11-29 – trước đây mỗi lần định vị tải lại Google Maps).
 */
export const ZoneMapView = memo(function ZoneMapView({ apiKey, mapId, zones, position, height = 220 }: {
  apiKey: string; mapId: string | null; zones: MapZone[]; position: MapPosition | null; height?: number;
}) {
  const web = useRef<ComponentRef<typeof WebView>>(null);
  const positionRef = useRef(position);
  positionRef.current = position;
  const zonesKey = JSON.stringify(zones);
  // Vị trí lúc dựng trang lấy từ ref: đổi vị trí không làm đổi trang.
  const html = useMemo(() => zoneMapHtml(apiKey, mapId, JSON.parse(zonesKey) as MapZone[], positionRef.current), [apiKey, mapId, zonesKey]);
  useEffect(() => {
    web.current?.injectJavaScript(zoneMapPositionScript(position));
  }, [position]);
  return (
    <View style={{ height, borderRadius: 12, overflow: 'hidden' }} testID="zone-map">
      <WebView ref={web} originWhitelist={['*']} source={{ html, baseUrl: currentServer() || undefined }}
        onLoadEnd={() => web.current?.injectJavaScript(zoneMapPositionScript(positionRef.current))}
        javaScriptEnabled scrollEnabled={false} />
    </View>
  );
});
