import { useQuery } from '@tanstack/react-query';
import { Alert, Spin } from 'antd';
import { useEffect, useRef, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { vi } from '@/i18n/vi';

// Google Maps (quyết định 2026-11-23): Maps JavaScript API nạp trực tiếp từ Google (không thêm gói npm). API key trình duyệt đặt ở
// Quản trị → Cấu hình hệ thống (Maps:Google:ApiKey); chưa đặt thì các màn hình vẫn dùng ô nhập tọa độ như cũ.

/* eslint-disable @typescript-eslint/no-explicit-any */
type GoogleNs = any;

let loading: Promise<GoogleNs> | null = null;

function loadGoogleMaps(apiKey: string): Promise<GoogleNs> {
  const w = window as any;
  if (w.google?.maps) return Promise.resolve(w.google);
  if (loading) return loading;
  loading = new Promise((resolve, reject) => {
    const callback = `__emsMapsReady${Date.now()}`;
    w[callback] = () => resolve(w.google);
    w.gm_authFailure = () => reject(new Error(vi.maps.authFailed));
    const script = document.createElement('script');
    script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(apiKey)}&callback=${callback}&language=vi&region=VN`;
    script.async = true;
    script.onerror = () => { loading = null; reject(new Error(vi.maps.loadFailed)); };
    document.head.appendChild(script);
  });
  return loading;
}

export function useMapConfig() {
  return useQuery({ queryKey: ['mapConfig'], queryFn: () => unwrap(api.GET('/api/v1/Map_Config')), staleTime: 10 * 60_000 });
}

export interface MapCircle {
  key: string;
  name: string;
  latitude: number;
  longitude: number;
  radiusMeters: number;
  color?: string;
}

export interface MapPoint {
  key: string;
  latitude: number;
  longitude: number;
  title: string;
  color?: string;
}

/**
 * Bản đồ Google: vẽ vùng (hình tròn có bán kính) và điểm. <paramref name="editable"/>: vùng có thể kéo/đổi bán kính, nhấp bản đồ để đặt tâm –
 * <paramref name="onEdit"/> nhận tọa độ (6 chữ số thập phân) và bán kính (m).
 */
export function GoogleMap({ circles = [], points = [], height = 360, editable, onEdit }: {
  circles?: MapCircle[];
  points?: MapPoint[];
  height?: number;
  editable?: MapCircle | null;
  onEdit?: (value: { latitude: number; longitude: number; radiusMeters: number }) => void;
}) {
  const config = useMapConfig();
  const host = useRef<HTMLDivElement>(null);
  const map = useRef<any>(null);
  const shapes = useRef<any[]>([]);
  const editShape = useRef<any>(null);
  const [error, setError] = useState<string | null>(null);
  const key = config.data?.googleApiKey ?? null;
  const onEditRef = useRef(onEdit);
  onEditRef.current = onEdit;

  // Khởi tạo bản đồ một lần khi có key.
  useEffect(() => {
    if (!key || !host.current) return;
    let cancelled = false;
    loadGoogleMaps(key).then((google) => {
      if (cancelled || !host.current || map.current) return;
      map.current = new google.maps.Map(host.current, {
        center: { lat: 16.047, lng: 108.206 }, zoom: 15, mapId: config.data?.mapId || undefined, streetViewControl: false, mapTypeControl: true,
      });
      map.current.addListener('click', (e: any) => {
        if (!onEditRef.current || !e.latLng) return;
        const r = editShape.current?.getRadius?.() ?? 200;
        onEditRef.current({ latitude: round6(e.latLng.lat()), longitude: round6(e.latLng.lng()), radiusMeters: Math.round(r) });
      });
      setError(null);
      draw();
    }).catch((e: Error) => setError(e.message));
    return () => { cancelled = true; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key]);

  // Vẽ lại khi dữ liệu đổi.
  useEffect(() => { draw(); });

  function draw() {
    const google = (window as any).google;
    if (!map.current || !google?.maps) return;
    shapes.current.forEach((s) => s.setMap(null));
    shapes.current = [];
    const bounds = new google.maps.LatLngBounds();
    for (const c of circles) {
      if (editable && c.key === editable.key) continue;
      const circle = new google.maps.Circle({ map: map.current, center: { lat: c.latitude, lng: c.longitude }, radius: c.radiusMeters,
        strokeColor: c.color ?? '#1677ff', strokeWeight: 2, fillColor: c.color ?? '#1677ff', fillOpacity: 0.12 });
      const marker = new google.maps.Marker({ map: map.current, position: { lat: c.latitude, lng: c.longitude }, title: c.name });
      shapes.current.push(circle, marker);
      bounds.union(circle.getBounds());
    }
    for (const p of points) {
      const marker = new google.maps.Marker({ map: map.current, position: { lat: p.latitude, lng: p.longitude }, title: p.title,
        icon: { path: google.maps.SymbolPath.CIRCLE, scale: 7, fillColor: p.color ?? '#fa8c16', fillOpacity: 1, strokeColor: '#fff', strokeWeight: 2 } });
      shapes.current.push(marker);
      bounds.extend({ lat: p.latitude, lng: p.longitude });
    }
    if (editable) {
      if (!editShape.current) {
        editShape.current = new google.maps.Circle({ map: map.current, editable: true, draggable: true, strokeColor: '#52c41a', strokeWeight: 2,
          fillColor: '#52c41a', fillOpacity: 0.18 });
        const emit = () => {
          const c = editShape.current.getCenter();
          onEditRef.current?.({ latitude: round6(c.lat()), longitude: round6(c.lng()), radiusMeters: Math.round(editShape.current.getRadius()) });
        };
        editShape.current.addListener('dragend', emit);
        editShape.current.addListener('radius_changed', emit);
      }
      const center = { lat: editable.latitude, lng: editable.longitude };
      const current = editShape.current.getCenter();
      if (!current || Math.abs(current.lat() - center.lat) > 1e-7 || Math.abs(current.lng() - center.lng) > 1e-7) editShape.current.setCenter(center);
      if (Math.abs(editShape.current.getRadius() - editable.radiusMeters) > 0.5) editShape.current.setRadius(editable.radiusMeters);
      bounds.union(editShape.current.getBounds());
    } else if (editShape.current) {
      editShape.current.setMap(null);
      editShape.current = null;
    }
    if (!bounds.isEmpty() && !map.current.__fitted) {
      map.current.fitBounds(bounds, 32);
      map.current.__fitted = true;
    }
  }

  if (config.isLoading) return <Spin />;
  if (!key) return <Alert type="info" showIcon message={vi.maps.noKey} />;
  return (
    <>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 8 }} />}
      <div ref={host} style={{ height, width: '100%', borderRadius: 8, overflow: 'hidden', border: '1px solid #f0f0f0' }} data-testid="google-map" />
    </>
  );
}

const round6 = (v: number) => Math.round(v * 1_000_000) / 1_000_000;
