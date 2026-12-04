// Bản đồ vùng chấm công (Google Maps – quyết định 2026-11-23): trang HTML nhỏ chạy Google Maps JavaScript API trong WebView (iPhone/Android) hoặc iframe
// (bản web xem thử). Dùng cùng API key trình duyệt với web (đặt ở Quản trị → Cấu hình hệ thống), nên iPhone dùng được Google Maps cả trong Expo Go.

import { language, tx } from '@/i18n';

export interface MapZone {
  name: string;
  latitude: number;
  longitude: number;
  radiusMeters: number;
}

export interface MapPosition {
  latitude: number;
  longitude: number;
  accuracy: number | null;
}

/** Khoảng cách (m) theo công thức haversine – để báo trong/ngoài vùng trước khi chấm (máy chủ vẫn là nơi quyết định). */
export function distanceMeters(a: { latitude: number; longitude: number }, b: { latitude: number; longitude: number }): number {
  const r = 6_371_000;
  const rad = (d: number) => (d * Math.PI) / 180;
  const dLat = rad(b.latitude - a.latitude);
  const dLon = rad(b.longitude - a.longitude);
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(rad(a.latitude)) * Math.cos(rad(b.latitude)) * Math.sin(dLon / 2) ** 2;
  return 2 * r * Math.asin(Math.sqrt(h));
}

/** Vùng gần nhất và có nằm trong bán kính không. */
export function nearestZone(position: MapPosition, zones: MapZone[]): { zone: MapZone; distance: number; inside: boolean } | null {
  let best: { zone: MapZone; distance: number; inside: boolean } | null = null;
  for (const zone of zones) {
    const distance = distanceMeters(position, zone);
    if (!best || distance < best.distance) best = { zone, distance, inside: distance <= zone.radiusMeters };
  }
  return best;
}

/** JSON nhúng an toàn trong thẻ script (không thể đóng thẻ sớm). */
const embed = (value: unknown) => JSON.stringify(value).replace(/</g, '\\u003c');

/**
 * Trang bản đồ. Vị trí người dùng cập nhật sau bằng window.setMe(...) (xem zoneMapPositionScript) – bấm "Định vị" không tải lại Google Maps
 * (mỗi lần tải lại là một lượt tính phí; tối ưu 2026-11-29).
 */
export function zoneMapHtml(apiKey: string, mapId: string | null, zones: MapZone[], position: MapPosition | null): string {
  return `<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1">
<style>html,body,#map{margin:0;padding:0;height:100%;width:100%;font-family:-apple-system,Segoe UI,Roboto,sans-serif}</style></head>
<body><div id="map"></div><script>
var zones=${embed(zones)},me=${embed(position)},mapId=${embed(mapId)},map=null,zoneBounds=null,meMarker=null,meCircle=null;
function drawMe(){
  if(!map||!me)return;
  var p={lat:me.latitude,lng:me.longitude};
  if(meMarker)meMarker.setPosition(p);
  else meMarker=new google.maps.Marker({map:map,position:p,title:${embed(tx.misc.myPosition)},icon:{path:google.maps.SymbolPath.CIRCLE,scale:8,fillColor:'#52c41a',fillOpacity:1,strokeColor:'#fff',strokeWeight:2}});
  if(me.accuracy){
    if(meCircle){meCircle.setCenter(p);meCircle.setRadius(me.accuracy);}
    else meCircle=new google.maps.Circle({map:map,center:p,radius:me.accuracy,strokeOpacity:0,fillColor:'#52c41a',fillOpacity:0.15});
  }else if(meCircle){meCircle.setMap(null);meCircle=null;}
  if(zones.length){var b=new google.maps.LatLngBounds();b.union(zoneBounds);b.extend(p);map.fitBounds(b,24);}
  else map.setCenter(p);
}
window.setMe=function(p){
  me=p;
  if(!p){if(meMarker){meMarker.setMap(null);meMarker=null;}if(meCircle){meCircle.setMap(null);meCircle=null;}return;}
  drawMe();
};
function init(){
  var center=me?{lat:me.latitude,lng:me.longitude}:zones.length?{lat:zones[0].latitude,lng:zones[0].longitude}:{lat:16.047,lng:108.206};
  var opts={center:center,zoom:16,disableDefaultUI:true,zoomControl:true,gestureHandling:'greedy'};
  if(mapId)opts.mapId=mapId;
  map=new google.maps.Map(document.getElementById('map'),opts);zoneBounds=new google.maps.LatLngBounds();
  zones.forEach(function(z){
    var c=new google.maps.Circle({map:map,center:{lat:z.latitude,lng:z.longitude},radius:z.radiusMeters,strokeColor:'#1677ff',strokeWeight:2,fillColor:'#1677ff',fillOpacity:0.12});
    new google.maps.Marker({map:map,position:{lat:z.latitude,lng:z.longitude},title:z.name,label:{text:z.name,fontSize:'11px'}});
    zoneBounds.union(c.getBounds());
  });
  if(me)drawMe();
  else if(zones.length>1)map.fitBounds(zoneBounds,24);
}
window.gm_authFailure=function(){var p=document.createElement('p');p.style.cssText='padding:12px;color:#cf1322';p.textContent=${embed(tx.misc.mapKeyRejected)};document.body.innerHTML='';document.body.appendChild(p);};
</script><script async src="https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(apiKey)}&callback=init&language=${language}&region=VN"></script></body></html>`;
}

/** Lệnh JS gửi vị trí mới vào trang bản đồ đang mở (WebView.injectJavaScript); trang chưa sẵn sàng thì bỏ qua – vị trí gửi lại khi tải xong. */
export function zoneMapPositionScript(position: MapPosition | null): string {
  return `window.setMe&&window.setMe(${embed(position)});true;`;
}
