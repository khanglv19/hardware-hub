import { useQuery } from "@tanstack/react-query";
import { api, ApiError } from "./api";
import type { Permission, User } from "./types";

export const SESSION_KEY = ["session"];

/** Người đang đăng nhập; `null` là chưa đăng nhập, `undefined` là đang hỏi máy chủ. */
export function useSession() {
  return useQuery({
    queryKey: SESSION_KEY,
    queryFn: async () => {
      try {
        return await api.get<User>("session");
      } catch (error) {
        if (error instanceof ApiError && error.code === "unauthenticated") return null;
        throw error;
      }
    },
    staleTime: 60_000,
  });
}

/** Chỉ để ẩn bớt nút trên màn hình. Máy chủ mới là nơi quyết định được làm hay không. */
export function useCan() {
  const { data } = useSession();
  return (permission: Permission) => data?.permissions.includes(permission) ?? false;
}
