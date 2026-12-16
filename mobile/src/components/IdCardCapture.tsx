import Ionicons from '@expo/vector-icons/Ionicons';
import { CameraView, useCameraPermissions, type BarcodeScanningResult } from 'expo-camera';
import { useRef, useState } from 'react';
import { Linking, Modal, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { tx } from '@/i18n';
import type { Photo } from '@/lib/face';
import { looksLikeCccd, qrName } from '@/lib/identity';
import { colors, themedStyles } from '@/lib/theme';
import { Button, ButtonRow, Notice, Tag } from './ui';

export interface IdCardResult {
  front: Photo;
  back: Photo;
  /** Chuỗi QR quét được (null → máy chủ tự đọc QR trên ảnh). */
  qr: string | null;
}

/**
 * Chụp CCCD bằng camera sau (expo-camera – Android và iOS, kể cả Expo Go): trong lúc chụp, camera quét mã QR liên tục (thẻ gắn chip: QR mặt trước;
 * thẻ căn cước 2024: QR mặt sau) và chỉ nhận chuỗi trông như CCCD. Hai bước: mặt trước → mặt sau. Ảnh giữ bước xử lý để đúng hướng (EXIF Android).
 */
export function IdCardCapture({ visible, onDone, onCancel, mode = 'idCard', onDocument, documentTitle, documentHint, frame = 'card' }: {
  visible: boolean;
  onDone?: (result: IdCardResult) => void;
  onCancel: () => void;
  /** 'document' (bước 7 – tài khoản nhận lương): chụp MỘT ảnh chứng từ (thẻ ngân hàng/sao kê), không quét QR. */
  mode?: 'idCard' | 'document';
  onDocument?: (photo: Photo) => void;
  /** Chữ hướng dẫn của chế độ một chứng từ (mặc định: chứng từ tài khoản nhận lương). */
  documentTitle?: string;
  documentHint?: string;
  /** Khung căn: 'card' = thẻ ID-1 nằm ngang; 'page' = trang giấy A4 đứng (chứng chỉ, quyết định, biên bản). */
  frame?: 'card' | 'page';
}) {
  const t = tx.identity;
  const single = mode === 'document';
  const [permission, requestPermission] = useCameraPermissions();
  const camera = useRef<CameraView>(null);
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);
  const [front, setFront] = useState<Photo | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const close = (result?: IdCardResult) => {
    setFront(null);
    setQr(null);
    setReady(false);
    setError(null);
    if (result) onDone?.(result);
    else onCancel();
  };

  const scanned = ({ data }: BarcodeScanningResult) => {
    if (!qr && looksLikeCccd(data)) setQr(data.trim());
  };

  const shoot = async () => {
    if (!camera.current || busy) return;
    setBusy(true);
    setError(null);
    try {
      const picture = await camera.current.takePictureAsync({ quality: 0.7, skipProcessing: false, shutterSound: false });
      if (single) {
        setReady(false);
        onDocument?.({ uri: picture.uri });
      } else if (!front) setFront({ uri: picture.uri });
      else close({ front, back: { uri: picture.uri }, qr });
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
            <Notice tone="primary" text={t.cameraWhy} />
            {permission.canAskAgain
              ? <Button title={tx.face.allowCamera} icon="camera" variant="primary" onPress={() => void requestPermission()} testID="id-allow-camera" />
              : <Button title={tx.face.openSettings} icon="settings" onPress={() => void Linking.openSettings()} />}
            <Button title={tx.common.cancel} onPress={() => close()} />
          </View>
        ) : (
          <>
            <View style={styles.cameraWrap}>
              <CameraView ref={camera} style={styles.camera} facing="back" animateShutter={false} onCameraReady={() => setReady(true)}
                barcodeScannerSettings={single ? undefined : { barcodeTypes: ['qr'] }} onBarcodeScanned={single || qr ? undefined : scanned} />
              <View pointerEvents="none" style={frame === 'page' ? styles.page : styles.card} />
            </View>
            <View style={styles.panel}>
              {!single && <Text style={styles.progress}>{tx.face.step(front ? 2 : 1, 2)}</Text>}
              <View style={styles.instruction}>
                <Ionicons name="card" size={34} color={colors.primary} />
                <View style={{ flex: 1 }}>
                  <Text style={styles.title}>{single ? documentTitle ?? tx.bank.shootDocument : front ? t.shootBack : t.shootFront}</Text>
                  <Text style={styles.hint}>{single ? documentHint ?? tx.bank.shootDocumentHint : t.shootHint}</Text>
                </View>
              </View>
              {single ? null : qr
                ? <Tag tone="success" icon="qr-code" text={t.qrScanned(qrName(qr))} />
                : <Tag tone="default" icon="scan" text={t.qrScanning} />}
              <Notice tone="danger" text={error} />
              <ButtonRow>
                <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={() => close()} /></View>
                <View style={{ flex: 2 }}>
                  <Button title={tx.face.capture} icon="camera" variant="primary" big onPress={() => void shoot()} loading={busy} disabled={!ready} testID="id-shutter" />
                </View>
              </ButtonRow>
            </View>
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
  // Khung tỉ lệ thẻ ID-1 (85,6 × 54 mm ≈ 1,585) để người dùng đặt thẻ vừa khung.
  card: {
    position: 'absolute', alignSelf: 'center', top: '30%', width: '86%', aspectRatio: 1.585, borderRadius: 14,
    borderWidth: 3, borderColor: 'rgba(255,255,255,0.85)', borderStyle: 'dashed',
  },
  // Khung trang A4 đứng (210 × 297 mm ≈ 0,707).
  page: {
    position: 'absolute', alignSelf: 'center', top: '6%', height: '88%', aspectRatio: 0.707, borderRadius: 8,
    borderWidth: 3, borderColor: 'rgba(255,255,255,0.85)', borderStyle: 'dashed',
  },
  panel: { padding: 16, gap: 12, backgroundColor: colors.card, borderTopLeftRadius: 18, borderTopRightRadius: 18 },
  progress: { fontSize: 13, color: colors.muted },
  instruction: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  title: { fontSize: 18, fontWeight: '700', color: colors.text, textAlign: 'left' },
  hint: { fontSize: 14, color: colors.muted, marginTop: 2 },
}));
