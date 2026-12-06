/** Tài khoản loại đối tác (cổng EXT – chốt 2026-11-14) chỉ dùng khu /portal, không thấy menu nội bộ. Tách riêng để khung nội bộ không kéo theo mã cổng. */
export const isPortalUser = (type: string | null | undefined) => type === 'Partner';
