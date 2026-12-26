/** Khi chạy thử: thay cho dịch vụ VPC và tunnel, nối thẳng tới API đang chạy trên máy này. */
export default {
  fetch(request: Request, env: { SHOP_URL: string }): Promise<Response> {
    const url = new URL(request.url);
    return fetch(new Request(env.SHOP_URL + url.pathname + url.search, request));
  },
};
