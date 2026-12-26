import { createRemoteJWKSet, jwtVerify } from "jose";

/** Khóa công khai của Cloudflare Access; jose tự giữ và tự tải lại khi Cloudflare đổi khóa. */
const keySets = new Map<string, ReturnType<typeof createRemoteJWKSet>>();

/**
 * Email đã qua lớp chặn của Cloudflare Access, hoặc null. Access đứng trước cổng nên thường đã chặn rồi;
 * kiểm lại ở đây để lỡ ai tắt nhầm Access thì cổng vẫn đóng.
 */
export async function verifiedEmail(request: Request, env: Pick<GatewayEnv, "TEAM_DOMAIN" | "ACCESS_AUD">): Promise<string | null> {
  const token = request.headers.get("Cf-Access-Jwt-Assertion");
  if (!token || !env.TEAM_DOMAIN || !env.ACCESS_AUD) return null;
  let keys = keySets.get(env.TEAM_DOMAIN);
  if (!keys) {
    keys = createRemoteJWKSet(new URL("/cdn-cgi/access/certs", env.TEAM_DOMAIN));
    keySets.set(env.TEAM_DOMAIN, keys);
  }
  try {
    const { payload } = await jwtVerify(token, keys, { issuer: env.TEAM_DOMAIN, audience: env.ACCESS_AUD, algorithms: ["RS256"] });
    return typeof payload.email === "string" ? payload.email.toLowerCase() : null;
  } catch {
    return null;
  }
}
