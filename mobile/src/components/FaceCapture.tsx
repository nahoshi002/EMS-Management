import Ionicons from '@expo/vector-icons/Ionicons';
import { CameraView, useCameraPermissions } from 'expo-camera';
import { useRef, useState } from 'react';
import { Linking, Modal, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { tx } from '@/i18n';
import type { Photo } from '@/lib/face';
import { colors, themedStyles } from '@/lib/theme';
import { Button, ButtonRow, Notice, type IconName } from './ui';

export interface CaptureStep {
  title: string;
  hint: string;
  icon: IconName;
}

/** Bước chụp theo hướng thử thách của máy chủ: Left/Right là hướng của NGƯỜI chụp (trái/phải của bạn). */
export function turnStep(direction: string): CaptureStep {
  return direction === 'Left'
    ? { title: tx.face.turnLeft, hint: tx.face.turnHint, icon: 'arrow-back-circle' }
    : { title: tx.face.turnRight, hint: tx.face.turnHint, icon: 'arrow-forward-circle' };
}

export const frontStep = (): CaptureStep => ({ title: tx.face.lookStraight, hint: tx.face.straightHint, icon: 'happy' });

/**
 * Chụp khuôn mặt bằng camera trước (expo-camera – chạy trên cả Android và iOS, kể cả Expo Go): xin quyền camera, lần lượt từng bước (nhìn thẳng, quay đầu…),
 * trả các ảnh đã chụp. Ảnh KHÔNG lật gương (mirror=false) – máy chủ tính hướng quay đầu theo ảnh thật; không bỏ bước xử lý ảnh để hướng ảnh đúng
 * trên Android (EXIF). Ảnh nén chất lượng 0,6 để gửi nhanh.
 */
export function FaceCapture({ visible, steps, onDone, onCancel }: {
  visible: boolean;
  steps: CaptureStep[];
  onDone: (photos: Photo[]) => void;
  onCancel: () => void;
}) {
  const [permission, requestPermission] = useCameraPermissions();
  const camera = useRef<CameraView>(null);
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);
  const [photos, setPhotos] = useState<Photo[]>([]);
  const [error, setError] = useState<string | null>(null);
  const step = steps[photos.length];

  const close = (done?: Photo[]) => {
    setPhotos([]);
    setReady(false);
    setError(null);
    if (done) onDone(done);
    else onCancel();
  };

  const shoot = async () => {
    if (!camera.current || busy) return;
    setBusy(true);
    setError(null);
    try {
      const picture = await camera.current.takePictureAsync({ quality: 0.6, skipProcessing: false, shutterSound: false });
      const next = [...photos, { uri: picture.uri }];
      if (next.length >= steps.length) close(next);
      else setPhotos(next);
    } catch {
      setError(tx.face.captureFailed);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal visible={visible} animationType="slide" onRequestClose={() => close()} presentationStyle="fullScreen">
      <SafeAreaView style={styles.safe}>
        {!permission ? null : !permission.granted ? (
          <View style={styles.center}>
            <Ionicons name="camera-outline" size={48} color={colors.primary} />
            <Text style={styles.title}>{tx.face.cameraNeeded}</Text>
            <Notice tone="primary" text={tx.face.cameraWhy} />
            {permission.canAskAgain
              ? <Button title={tx.face.allowCamera} icon="camera" variant="primary" onPress={() => void requestPermission()} testID="face-allow-camera" />
              : <Button title={tx.face.openSettings} icon="settings" onPress={() => void Linking.openSettings()} />}
            <Button title={tx.common.cancel} onPress={() => close()} />
          </View>
        ) : (
          <>
            <View style={styles.cameraWrap}>
              <CameraView ref={camera} style={styles.camera} facing="front" mirror={false} animateShutter={false} onCameraReady={() => setReady(true)} />
              <View pointerEvents="none" style={styles.oval} />
            </View>
            {step && (
              <View style={styles.panel}>
                <Text style={styles.progress}>{tx.face.step(photos.length + 1, steps.length)}</Text>
                <View style={styles.instruction}>
                  <Ionicons name={step.icon} size={34} color={colors.primary} />
                  <View style={{ flex: 1 }}>
                    <Text style={styles.title}>{step.title}</Text>
                    <Text style={styles.hint}>{step.hint}</Text>
                  </View>
                </View>
                <Notice tone="danger" text={error} />
                <ButtonRow>
                  <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={() => close()} /></View>
                  <View style={{ flex: 2 }}>
                    <Button title={tx.face.capture} icon="camera" variant="primary" big onPress={() => void shoot()} loading={busy} disabled={!ready} testID="face-shutter" />
                  </View>
                </ButtonRow>
              </View>
            )}
          </>
        )}
      </SafeAreaView>
    </Modal>
  );
}

const styles = themedStyles(() => ({
  safe: { flex: 1, backgroundColor: colors.background },
  center: { flex: 1, alignItems: 'center', justifyContent: 'center', gap: 14, padding: 24 },
  cameraWrap: { flex: 1, margin: 12, borderRadius: 18, overflow: 'hidden', backgroundColor: '#000' },
  camera: { flex: 1 },
  oval: {
    position: 'absolute', alignSelf: 'center', top: '12%', width: '62%', height: '62%', borderRadius: 999,
    borderWidth: 3, borderColor: 'rgba(255,255,255,0.85)', borderStyle: 'dashed',
  },
  panel: { padding: 16, gap: 12, backgroundColor: colors.card, borderTopLeftRadius: 18, borderTopRightRadius: 18 },
  progress: { fontSize: 13, color: colors.muted },
  instruction: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  title: { fontSize: 18, fontWeight: '700', color: colors.text, textAlign: 'left' },
  hint: { fontSize: 14, color: colors.muted, marginTop: 2 },
}));
