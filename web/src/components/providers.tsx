"use client";

import { MutationCache, QueryCache, QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError } from "@/lib/api";
import { SESSION_KEY } from "@/lib/session";

function createClient(): QueryClient {
  // Phiên hết hạn ở bất kỳ yêu cầu nào thì coi như đã đăng xuất, khung trang sẽ chuyển về màn đăng nhập
  const onError = (error: Error) => {
    if (error instanceof ApiError && error.code === "unauthenticated") client.setQueryData(SESSION_KEY, null);
  };
  const client = new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        staleTime: 15_000,
        // Chỉ thử lại khi máy chủ đang khởi động hoặc rớt mạng, còn lỗi nghiệp vụ thì báo ngay
        retry: (count, error) => count < 3 && error instanceof ApiError && (error.code === "starting" || error.code === "offline"),
      },
    },
  });
  return client;
}

export function Providers({ children }: { children: React.ReactNode }) {
  const [client] = useState(createClient);
  return <QueryClientProvider client={client}>{children}</QueryClientProvider>;
}
