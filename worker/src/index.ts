interface Env {
  AI: Ai;
  AUTH_TOKEN: string;
  CF_ACCOUNT_ID?: string;
  CF_ANALYTICS_TOKEN?: string;
  TRANSCRIBE_LIMITER: RateLimit;
  AUTH_FAILED_LIMITER: RateLimit;
}

const FREE_NEURONS = 10_000;

const sha256 = async (s: string) =>
  crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));

async function authorized(header: string | null, token: string | undefined): Promise<boolean> {
  if (!header || !token) return false;
  const [a, b] = await Promise.all([sha256(header), sha256(`Bearer ${token}`)]);
  return crypto.subtle.timingSafeEqual(a, b);
}

const USAGE_QUERY = `query ($account: String!, $since: Time!, $until: Time!) {
  viewer {
    accounts(filter: { accountTag: $account }) {
      aiInferenceAdaptiveGroups(limit: 10, filter: { datetime_geq: $since, datetime_leq: $until }) {
        sum { totalNeurons }
      }
    }
  }
}`;

type UsageReply = {
  data?: { viewer?: { accounts?: { aiInferenceAdaptiveGroups?: { sum?: { totalNeurons?: number } }[] }[] } };
  errors?: { message: string }[];
};

async function neuronsToday(env: Env): Promise<{ neurons: number } | { usageError: string } | null> {
  if (!env.CF_ACCOUNT_ID || !env.CF_ANALYTICS_TOKEN) return null;
  const now = new Date();
  const since = new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate()));
  try {
    const r = await fetch("https://api.cloudflare.com/client/v4/graphql", {
      method: "POST",
      headers: { Authorization: `Bearer ${env.CF_ANALYTICS_TOKEN}`, "Content-Type": "application/json" },
      body: JSON.stringify({
        query: USAGE_QUERY,
        variables: { account: env.CF_ACCOUNT_ID, since: since.toISOString(), until: now.toISOString() },
      }),
    });
    const j = (await r.json()) as UsageReply;
    if (j.errors?.length) return { usageError: j.errors[0].message };
    const groups = j.data?.viewer?.accounts?.[0]?.aiInferenceAdaptiveGroups;
    if (!groups) return { usageError: `Unexpected analytics response (${r.status})` };
    return { neurons: groups.reduce((n, g) => n + (g.sum?.totalNeurons ?? 0), 0) };
  } catch (e) {
    return { usageError: String(e) };
  }
}

const tooMany = () =>
  Response.json({ error: "Rate limit exceeded, try again in a minute" }, { status: 429, headers: { "Retry-After": "60" } });

const hexOf = (buf: ArrayBuffer) =>
  [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, "0")).join("");

export default {
  async fetch(req: Request, env: Env): Promise<Response> {
    if (!(await authorized(req.headers.get("Authorization"), env.AUTH_TOKEN))) {
      const { success } = await env.AUTH_FAILED_LIMITER.limit({
        key: req.headers.get("cf-connecting-ip") ?? "unknown",
      });
      if (!success) return tooMany();
      return new Response("Unauthorized", { status: 401 });
    }

    if (req.method === "GET") {
      const usage = await neuronsToday(env);
      return Response.json({ ok: true, limit: FREE_NEURONS, ...usage });
    }
    if (req.method !== "POST") return new Response("Method not allowed", { status: 405 });

    if (!req.body || req.headers.get("Content-Length") === "0")
      return Response.json({ error: "Empty audio" }, { status: 400 });

    const { success } = await env.TRANSCRIBE_LIMITER.limit({
      key: hexOf(await sha256(`Bearer ${env.AUTH_TOKEN}`)),
    });
    if (!success) return tooMany();

    const url = new URL(req.url);
    const audio = { body: req.body, contentType: req.headers.get("Content-Type") ?? "audio/wav" };
    const language = url.searchParams.get("language") ?? undefined;
    const vad = url.searchParams.get("vad") !== "0";

    try {
      const r = await env.AI.run("@cf/openai/whisper-large-v3-turbo", {
        audio,
        language,
        vad_filter: vad,
      });
      return Response.json({ text: r.text, words: r.word_count });
    } catch (e) {
      return Response.json({ error: String(e) }, { status: 502 });
    }
  },
} satisfies ExportedHandler<Env>;
