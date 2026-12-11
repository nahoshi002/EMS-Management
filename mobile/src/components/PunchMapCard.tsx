import { useQuery } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { readLocation } from '@/lib/punch';
import { nearestZone, type MapPosition } from '@/lib/zoneMap';
import { tx } from '@/i18n';
import { Button, Card, Muted, Notice } from './ui';
import { ZoneMapView } from './ZoneMapView';

/**
 * Bản đồ vị trí so với vùng chấm công (Google Maps – quyết định 2026-11-23). Chỉ để người dùng tự kiểm tra trước khi chấm; máy chủ vẫn là nơi đối chiếu vùng.
 * Chưa đặt Google Maps API key → không hiện thẻ.
 */
export function PunchMapCard() {
  const { can } = useAuth();
  const allowed = can(P.mobilePunch.use);
  const [position, setPosition] = useState<MapPosition | null>(null);
  const [problem, setProblem] = useState<'denied' | 'unavailable' | null>(null);
  const [busy, setBusy] = useState(false);
  const config = useQuery({ queryKey: ['mapConfig'], queryFn: () => unwrap(api.GET('/api/v1/Map_Config')), enabled: allowed, staleTime: 10 * 60_000 });
  const zones = useQuery({ queryKey: ['myGeofences'], queryFn: () => unwrap(api.GET('/api/v1/Attendance_Geofence/Mine')), enabled: allowed, staleTime: 5 * 60_000 });
  const mapZones = useMemo(
    () => (zones.data ?? []).map((z) => ({ name: z.name, latitude: z.latitude, longitude: z.longitude, radiusMeters: z.radiusMeters })),
    [zones.data],
  );
  if (!allowed || !config.data?.googleApiKey) return null;

  const locate = async () => {
    setBusy(true);
    try {
      const r = await readLocation();
      setProblem(r.problem);
      setPosition(r.latitude !== null && r.longitude !== null ? { latitude: r.latitude, longitude: r.longitude, accuracy: r.accuracy } : null);
    } finally {
      setBusy(false);
    }
  };
  const near = position ? nearestZone(position, mapZones) : null;

  return (
    <Card title={tx.punchMap.title} icon="map-outline">
      <ZoneMapView apiKey={config.data.googleApiKey} mapId={config.data.mapId ?? null} zones={mapZones} position={position} />
      {near && (
        <Notice tone={near.inside ? 'success' : 'warning'}
          text={near.inside ? tx.punchMap.inside(near.zone.name)
            : (config.data.allowOutsideZone ? tx.punchMap.outside : tx.punchMap.outsideBlocked)(near.zone.name, Math.round(near.distance - near.zone.radiusMeters))} />
      )}
      {problem && <Notice tone="warning" text={!config.data.allowOutsideZone ? tx.punch.locationProblemBlocked : problem === 'denied' ? tx.punch.locationDenied : tx.punch.locationUnavailable} />}
      {mapZones.length === 0 && !zones.isLoading && <Muted>{tx.punchMap.noZones}</Muted>}
      <Button title={position ? tx.punchMap.refresh : tx.punchMap.locate} icon="locate" onPress={() => void locate()} loading={busy} />
    </Card>
  );
}
