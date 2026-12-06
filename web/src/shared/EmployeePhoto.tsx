import { UserOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Avatar } from 'antd';
import { rawFetch } from '@/api/client';
import { ApiError } from '@/api/problem';

/** Đọc ảnh thành data URL (ảnh đã thu về ≤ 512×512 nên nhỏ). */
function toDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}

/**
 * Ảnh cần đăng nhập nên không dùng <img src> trực tiếp: tải bằng token, null nếu chưa có ảnh (204/404).
 * Lưu data URL trong cache dùng chung: trước đây mỗi nơi tạo URL blob rồi thu hồi khi gỡ component – ảnh đã có trong cache (avatar ở thanh trên) làm
 * khung ảnh ở trang Hồ sơ nhận URL đã bị thu hồi (StrictMode gỡ/gắn lại) → ảnh không hiện.
 */
export function usePhoto(path: string | null) {
  const q = useQuery({
    queryKey: ['photo', path],
    queryFn: async () => {
      try {
        const response = await rawFetch(path!);
        return response.status === 204 ? null : await toDataUrl(await response.blob()); // 204 = chưa có ảnh
      } catch (e) {
        if (e instanceof ApiError && (e.status === 404 || e.status === 403)) return null;
        throw e;
      }
    },
    enabled: path !== null,
    staleTime: 5 * 60_000,
    retry: false,
  });
  return { url: q.data ?? null, loading: q.isLoading };
}

export function EmployeeAvatar({ path, size = 'default', alt }: { path: string | null; size?: number | 'small' | 'default' | 'large'; alt?: string }) {
  const { url } = usePhoto(path);
  return <Avatar size={size} src={url ?? undefined} icon={!url ? <UserOutlined /> : undefined} alt={alt} />;
}

/** Trình đổi/gỡ ảnh (có tải tệp lên) nằm ở EmployeePhotoEditor.tsx – tách 2026-12-06 để thanh trên chỉ nạp phần hiển thị ảnh. */
