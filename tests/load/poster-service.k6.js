import http from 'k6/http';
import { check, group, sleep } from 'k6';
import { Counter, Rate, Trend } from 'k6/metrics';

/**
 * k6 Load Test for Hawli PosterService
 *
 * Covers:
 *  - Public read traffic: feed listing (recent, urgent, search), post detail, comments
 *  - Authenticated traffic: following feed, media presign + local upload + fetch, comments, shares
 *  - Optional async post creation via ApiGateway -> RabbitMQ -> PosterService
 *
 * Quick start:
 *   k6 run tests/load/poster-service.k6.js
 *
 * Profiles (default: load):
 *   k6 run -e PROFILE=smoke  tests/load/poster-service.k6.js
 *   k6 run -e PROFILE=load   tests/load/poster-service.k6.js
 *   k6 run -e PROFILE=stress tests/load/poster-service.k6.js
 *
 * Custom URLs / Credentials:
 *   k6 run -e POSTER_URL=http://localhost:5020 -e USER_URL=http://localhost:5010 -e GATEWAY_URL=http://localhost:5000 tests/load/poster-service.k6.js
 *   k6 run -e TEST_EMAIL=user@example.com -e TEST_PASSWORD=Password123! tests/load/poster-service.k6.js
 */

const POSTER_URL = (__ENV.POSTER_URL || 'http://localhost:5020').replace(/\/+$/, '');
const USER_URL = (__ENV.USER_URL || 'http://localhost:5010').replace(/\/+$/, '');
const GATEWAY_URL = (__ENV.GATEWAY_URL || 'http://localhost:5000').replace(/\/+$/, '');
const PROFILE = (__ENV.PROFILE || 'load').toLowerCase();
const ENABLE_WRITES = (__ENV.ENABLE_WRITES || 'true').toLowerCase() === 'true';
const ENABLE_MEDIA = (__ENV.ENABLE_MEDIA || 'true').toLowerCase() === 'true';

const TEST_EMAIL = __ENV.TEST_EMAIL || 'k6-poster-loadtest@hawli.local';
const TEST_PASSWORD = __ENV.TEST_PASSWORD || 'K6LoadTest123!';

// Custom metrics for clear breakdown per operation
const feedDuration = new Trend('poster_feed_duration', true);
const detailDuration = new Trend('poster_detail_duration', true);
const commentWriteDuration = new Trend('poster_comment_write_duration', true);
const mediaUploadDuration = new Trend('poster_media_upload_duration', true);
const errorRate = new Rate('poster_error_rate');
const mediaUploadedCount = new Counter('poster_media_uploaded');

// Minimal valid 1x1 JPEG bytes for testing local media upload/download without external files
const TINY_JPEG_BYTES = new Uint8Array([
  0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10, 0x4a, 0x46, 0x49, 0x46, 0x00, 0x01,
  0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0xff, 0xdb, 0x00, 0x43,
  0x00, 0x03, 0x02, 0x02, 0x03, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03, 0x04,
  0x03, 0x03, 0x04, 0x05, 0x08, 0x05, 0x05, 0x04, 0x04, 0x05, 0x0a, 0x07,
  0x07, 0x06, 0x08, 0x0c, 0x0a, 0x0c, 0x0c, 0x0b, 0x0a, 0x0b, 0x0b, 0x0d,
  0x0e, 0x12, 0x10, 0x0d, 0x0e, 0x11, 0x0e, 0x0b, 0x0b, 0x10, 0x16, 0x10,
  0x11, 0x13, 0x14, 0x15, 0x15, 0x15, 0x0c, 0x0f, 0x17, 0x18, 0x16, 0x14,
  0x18, 0x12, 0x14, 0x15, 0x14, 0xff, 0xc0, 0x00, 0x0b, 0x08, 0x00, 0x01,
  0x00, 0x01, 0x01, 0x01, 0x11, 0x00, 0xff, 0xc4, 0x00, 0x14, 0x00, 0x01,
  0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
  0x00, 0x00, 0x00, 0x08, 0xff, 0xc4, 0x00, 0x14, 0x10, 0x01, 0x00, 0x00,
  0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
  0x00, 0x00, 0xff, 0xda, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3f, 0x00,
  0x7f, 0x00, 0xff, 0xd9,
]);

const PROFILES = {
  smoke: {
    scenarios: {
      browse_feed: {
        executor: 'constant-vus',
        vus: 2,
        duration: '15s',
        exec: 'browseFeedScenario',
      },
      authenticated_actions: {
        executor: 'constant-vus',
        vus: 1,
        duration: '15s',
        exec: 'authenticatedScenario',
      },
    },
  },
  load: {
    scenarios: {
      browse_feed: {
        executor: 'ramping-vus',
        startVUs: 0,
        stages: [
          { duration: '20s', target: 25 },
          { duration: '1m', target: 25 },
          { duration: '20s', target: 50 },
          { duration: '1m', target: 50 },
          { duration: '20s', target: 0 },
        ],
        gracefulRampDown: '10s',
        exec: 'browseFeedScenario',
      },
      authenticated_actions: {
        executor: 'ramping-vus',
        startVUs: 0,
        stages: [
          { duration: '20s', target: 5 },
          { duration: '1m', target: 10 },
          { duration: '1m', target: 10 },
          { duration: '20s', target: 0 },
        ],
        gracefulRampDown: '10s',
        exec: 'authenticatedScenario',
      },
    },
  },
  stress: {
    scenarios: {
      browse_feed: {
        executor: 'ramping-vus',
        startVUs: 0,
        stages: [
          { duration: '30s', target: 50 },
          { duration: '1m', target: 100 },
          { duration: '1m', target: 200 },
          { duration: '30s', target: 0 },
        ],
        gracefulRampDown: '15s',
        exec: 'browseFeedScenario',
      },
      authenticated_actions: {
        executor: 'ramping-vus',
        startVUs: 0,
        stages: [
          { duration: '30s', target: 10 },
          { duration: '1m', target: 25 },
          { duration: '1m', target: 40 },
          { duration: '30s', target: 0 },
        ],
        gracefulRampDown: '15s',
        exec: 'authenticatedScenario',
      },
    },
  },
};

const selectedProfile = PROFILES[PROFILE] || PROFILES.load;

export const options = {
  scenarios: selectedProfile.scenarios,
  thresholds: {
    http_req_failed: ['rate<0.02'],
    poster_error_rate: ['rate<0.02'],
    poster_feed_duration: ['p(95)<300', 'p(99)<600'],
    poster_detail_duration: ['p(95)<250', 'p(99)<500'],
    poster_comment_write_duration: ['p(95)<400'],
    poster_media_upload_duration: ['p(95)<500'],
  },
};

function authHeaders(token) {
  return {
    Authorization: `Bearer ${token}`,
    'Content-Type': 'application/json',
  };
}

function getOrRegisterTestUser() {
  const loginRes = http.post(
    `${USER_URL}/api/auth/login`,
    JSON.stringify({ email: TEST_EMAIL, password: TEST_PASSWORD }),
    { headers: { 'Content-Type': 'application/json' } }
  );

  if (loginRes.status === 200) {
    return loginRes.json();
  }

  const registerRes = http.post(
    `${USER_URL}/api/auth/register`,
    JSON.stringify({
      email: TEST_EMAIL,
      password: TEST_PASSWORD,
      fullName: 'k6 Poster Load Tester',
      userType: 'Individual',
    }),
    { headers: { 'Content-Type': 'application/json' } }
  );

  if (registerRes.status === 201 || registerRes.status === 200) {
    return registerRes.json();
  }

  console.warn(`Could not authenticate test user (${registerRes.status}): ${registerRes.body}`);
  return null;
}

function fetchPostIds() {
  const res = http.get(`${POSTER_URL}/api/posts?page=1&pageSize=20`);
  if (res.status !== 200) {
    return [];
  }
  const body = res.json();
  return (body.items || []).map((item) => item.id);
}

function seedOnePostIfEmpty(token) {
  let postIds = fetchPostIds();
  if (postIds.length > 0 || !token) {
    return postIds;
  }

  // Enqueue one campaign post via ApiGateway -> RabbitMQ -> PosterService
  const enqueueRes = http.post(
    `${GATEWAY_URL}/api/posts`,
    JSON.stringify({
      title: 'k6 Seed Campaign',
      story: 'Automated seed campaign created for PosterService load testing.',
      goalAmount: 5000,
      currency: 'USD',
      paypalLink: 'https://paypal.me/hawlik6seed',
    }),
    { headers: authHeaders(token) }
  );

  if (enqueueRes.status === 202) {
    // Give RabbitMQ consumer a moment to persist the post
    for (let i = 0; i < 10; i++) {
      sleep(0.5);
      postIds = fetchPostIds();
      if (postIds.length > 0) {
        break;
      }
    }
  } else {
    console.warn(`Seed post enqueue returned ${enqueueRes.status}: ${enqueueRes.body}`);
  }

  return postIds;
}

export function setup() {
  const health = http.get(`${POSTER_URL}/health/live`);
  check(health, { 'PosterService /health/live is 200': (r) => r.status === 200 });

  const auth = getOrRegisterTestUser();
  const token = auth ? auth.accessToken : null;
  const postIds = seedOnePostIfEmpty(token);

  console.log(
    `[k6 setup] Profile=${PROFILE} | Poster=${POSTER_URL} | Auth=${token ? 'OK' : 'NONE'} | SeededPosts=${postIds.length}`
  );

  return { token, postIds };
}

/**
 * Scenario 1: Public read-heavy browsing (feed, urgent sort, search, post detail, comments)
 */
export function browseFeedScenario(data) {
  group('Public Feed & Detail', () => {
    // 1. Recent feed
    const recentRes = http.get(`${POSTER_URL}/api/posts?sort=recent&page=1&pageSize=12`, {
      tags: { endpoint: 'get_feed_recent' },
    });
    feedDuration.add(recentRes.timings.duration);
    const recentOk = check(recentRes, {
      'GET /api/posts (recent) 200': (r) => r.status === 200,
    });
    errorRate.add(!recentOk);

    // 2. Urgent feed
    const urgentRes = http.get(`${POSTER_URL}/api/posts?sort=urgent&page=1&pageSize=12`, {
      tags: { endpoint: 'get_feed_urgent' },
    });
    feedDuration.add(urgentRes.timings.duration);
    const urgentOk = check(urgentRes, {
      'GET /api/posts (urgent) 200': (r) => r.status === 200,
    });
    errorRate.add(!urgentOk);

    // 3. Search query
    const searchRes = http.get(`${POSTER_URL}/api/posts?q=relief&page=1&pageSize=12`, {
      tags: { endpoint: 'get_feed_search' },
    });
    feedDuration.add(searchRes.timings.duration);
    const searchOk = check(searchRes, {
      'GET /api/posts (search) 200': (r) => r.status === 200,
    });
    errorRate.add(!searchOk);

    // 4. Post detail + comments
    const ids = data.postIds || [];
    if (ids.length > 0) {
      const postId = ids[Math.floor(Math.random() * ids.length)];

      const detailRes = http.get(`${POSTER_URL}/api/posts/${postId}`, {
        tags: { endpoint: 'get_post_detail' },
      });
      detailDuration.add(detailRes.timings.duration);
      const detailOk = check(detailRes, {
        'GET /api/posts/{id} 200': (r) => r.status === 200,
      });
      errorRate.add(!detailOk);

      const commentsRes = http.get(`${POSTER_URL}/api/posts/${postId}/comments`, {
        tags: { endpoint: 'get_post_comments' },
      });
      const commentsOk = check(commentsRes, {
        'GET /api/posts/{id}/comments 200': (r) => r.status === 200,
      });
      errorRate.add(!commentsOk);
    }
  });

  sleep(Math.random() * 0.8 + 0.2);
}

/**
 * Scenario 2: Authenticated user actions (following feed, media presign/upload/read, comments, shares)
 */
export function authenticatedScenario(data) {
  if (!data.token) {
    sleep(1);
    return;
  }

  const headers = authHeaders(data.token);

  group('Authenticated Following Feed', () => {
    const res = http.get(`${POSTER_URL}/api/posts/following?page=1&pageSize=12`, {
      headers,
      tags: { endpoint: 'get_following_feed' },
    });
    const ok = check(res, { 'GET /api/posts/following 200': (r) => r.status === 200 });
    errorRate.add(!ok);
  });

  if (ENABLE_MEDIA) {
    group('Local Media Upload & Fetch', () => {
      const presignRes = http.post(
        `${POSTER_URL}/api/posts/media/upload-url`,
        JSON.stringify({
          fileName: `k6-img-${__VU}-${__ITER}.jpg`,
          contentType: 'image/jpeg',
          sizeBytes: TINY_JPEG_BYTES.byteLength,
        }),
        { headers, tags: { endpoint: 'post_media_upload_url' } }
      );

      const presignOk = check(presignRes, {
        'POST /api/posts/media/upload-url 200': (r) => r.status === 200,
      });
      errorRate.add(!presignOk);

      if (presignOk) {
        const { storageKey } = presignRes.json();
        const directUploadUrl = `${POSTER_URL}/api/posts/media/upload/${storageKey}`;
        const directFileUrl = `${POSTER_URL}/api/posts/media/files/${storageKey}`;

        const putRes = http.put(directUploadUrl, TINY_JPEG_BYTES.buffer, {
          headers: {
            Authorization: `Bearer ${data.token}`,
            'Content-Type': 'image/jpeg',
          },
          tags: { endpoint: 'put_media_local_upload' },
        });
        mediaUploadDuration.add(putRes.timings.duration);
        const putOk = check(putRes, {
          'PUT /api/posts/media/upload/{key} 200': (r) => r.status === 200,
        });
        errorRate.add(!putOk);

        if (putOk) {
          mediaUploadedCount.add(1);
          const getRes = http.get(directFileUrl, {
            tags: { endpoint: 'get_media_local_file' },
          });
          const getOk = check(getRes, {
            'GET /api/posts/media/files/{key} 200': (r) => r.status === 200,
          });
          errorRate.add(!getOk);
        }
      }
    });
  }

  const ids = data.postIds || [];
  if (ENABLE_WRITES && ids.length > 0) {
    const postId = ids[Math.floor(Math.random() * ids.length)];

    group('Post Engagement (Comment & Share)', () => {
      const commentRes = http.post(
        `${POSTER_URL}/api/posts/${postId}/comments`,
        JSON.stringify({ content: `k6 load test support message (VU ${__VU}, iter ${__ITER})` }),
        { headers, tags: { endpoint: 'post_comment' } }
      );
      commentWriteDuration.add(commentRes.timings.duration);
      const commentOk = check(commentRes, {
        'POST /api/posts/{id}/comments 201': (r) => r.status === 201,
      });
      errorRate.add(!commentOk);

      // Clean up created comment so the DB does not grow unboundedly during long runs
      if (commentOk) {
        const createdId = commentRes.json('id');
        if (createdId) {
          const delRes = http.del(`${POSTER_URL}/api/comments/${createdId}`, null, {
            headers,
            tags: { endpoint: 'delete_comment' },
          });
          const delOk = check(delRes, {
            'DELETE /api/comments/{id} 204': (r) => r.status === 204,
          });
          errorRate.add(!delOk);
        }
      }

      const shareRes = http.post(
        `${POSTER_URL}/api/posts/${postId}/share`,
        JSON.stringify({ channel: 'Link' }),
        { headers, tags: { endpoint: 'post_share' } }
      );
      const shareOk = check(shareRes, {
        'POST /api/posts/{id}/share 200': (r) => r.status === 200,
      });
      errorRate.add(!shareOk);
    });
  }

  sleep(Math.random() * 1.0 + 0.5);
}
