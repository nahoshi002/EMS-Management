import { useMutation, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { App } from 'antd';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';

interface Options<TData> {
  /** Các khóa truy vấn cần làm mới sau khi thành công (so khớp theo tiền tố). */
  invalidate?: QueryKey[];
  success?: string | ((data: TData) => string);
  onSuccess?: (data: TData) => void;
}

/** Mutation dùng chung: báo thành công/lỗi bằng message và làm mới dữ liệu liên quan. */
export function useApiMutation<TVars, TData>(fn: (vars: TVars) => Promise<TData>, options: Options<TData> = {}) {
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  return useMutation({
    mutationFn: fn,
    onSuccess: async (data) => {
      await Promise.all((options.invalidate ?? []).map((queryKey) => queryClient.invalidateQueries({ queryKey })));
      const text = typeof options.success === 'function' ? options.success(data) : (options.success ?? vi.common.done);
      message.success(text);
      options.onSuccess?.(data);
    },
    onError: (error) => {
      message.error(errorMessage(error), 6);
    },
  });
}
