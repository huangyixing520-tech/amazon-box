#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DOTNET="${DOTNET:-dotnet}"
PORT="${SHOPICK_SMOKE_PORT:-5088}"
OUTPUT="$(mktemp -d)"
LOG="$(mktemp)"
INPUT="$OUTPUT/input.png"
MEMORY="$OUTPUT/memory"

python3 - "$INPUT" <<'PY'
import base64
import pathlib
import sys

pathlib.Path(sys.argv[1]).write_bytes(base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
))
PY

cleanup() {
  if [[ -n "${PID:-}" ]]; then
    kill "$PID" 2>/dev/null || true
    wait "$PID" 2>/dev/null || true
  fi
  rm -rf "$OUTPUT" "$LOG"
}
trap cleanup EXIT

SHOPICK_FAKE_GENERATION=1 \
SHOPICK_OUTPUT_PATH="$OUTPUT" \
SHOPICK_MEMORY_PATH="$MEMORY" \
SHOPICK_CONTEXT_COMPACT_CHARS=1000 \
SHOPICK_API_TOKEN="smoke-token" \
"$DOTNET" run --configuration Release --no-build \
  --project "$ROOT/src/Shopick.Api/Shopick.Api.csproj" \
  -- --urls "http://127.0.0.1:$PORT" >"$LOG" 2>&1 &
PID=$!

for _ in {1..30}; do
  if curl --fail --silent "http://127.0.0.1:$PORT/health" >/dev/null; then
    break
  fi
  sleep 1
done

HEALTH="$(curl --fail --silent "http://127.0.0.1:$PORT/health")"
python3 - "$HEALTH" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["status"] == "ok", payload
assert payload["skillReady"] is True, payload
assert set(payload["installedSkills"]) == {
    "suite", "selling-points", "aplus", "listing", "amazon-scene",
    "china-main-image", "china-seeding", "white-background"
}, payload
assert payload["fakeGeneration"] is True, payload
assert payload["agentArchitecture"] == "route-execute", payload
PY

STATUS="$(curl --silent --output /dev/null --write-out "%{http_code}" \
  -F "skillId=suite" \
  -F "prompt=生成测试套图" \
  -F "salesRegion=日本（Japan）" \
  -F "language=日语（Japanese）" \
  -F "platform=Rakuten" \
  -F "aPlusType=高级 A+（1460 × 600）" \
  -F "generateMobileAPlus=true" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
[[ "$STATUS" == "401" ]]

NO_IMAGE_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=suite" \
  -F "prompt=生成测试套图" \
  -F "salesRegion=日本（Japan）" \
  -F "language=日语（Japanese）" \
  -F "platform=Rakuten" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$NO_IMAGE_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["images"] == [], payload
assert payload["videos"] == [], payload
assert "上传" in payload["message"], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["respond"], payload
assert "Skill" in payload["plan"]["intent"], payload
assert "未提供素材" in payload["plan"]["asset_understanding"], payload
PY

RAW_IMAGE_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-raw-image-session" \
  -F "creationMode=image" \
  -F "generationCount=2" \
  -F "prompt=生成一张面向美国市场的极简厨房商品场景图" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$RAW_IMAGE_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 2, payload
assert payload["videos"] == [], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["image"], payload
assert "裸生图模型" in payload["message"], payload
assert "直接生成" in payload["plan"]["intent"], payload
assert "未提供素材" in payload["plan"]["asset_understanding"], payload
PY

DIRECT_AGENT_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-direct-agent-session" \
  -F "creationMode=agent" \
  -F "prompt=我的商品面向美国市场，主图构图应该注意什么？" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$DIRECT_AGENT_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["images"] == [], payload
assert payload["videos"] == [], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["respond"], payload
assert "构图" in payload["message"], payload
assert "视觉设计建议" in payload["plan"]["intent"], payload
PY

REFUSAL_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=suite" \
  -F "conversationId=smoke-refusal-session" \
  -F "creationMode=agent" \
  -F "prompt=帮我写一段 Python 代码" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$REFUSAL_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["images"] == [], payload
assert payload["videos"] == [], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["respond"], payload
assert "只处理电商视觉设计" in payload["message"], payload
PY

LONG_PROMPT="$(python3 - <<'PY'
print("生成测试套图，突出材质与使用场景。" * 80)
PY
)"
RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=suite" \
  -F "conversationId=smoke-image-session" \
  -F "creationMode=agent" \
  -F "generationCount=3" \
  -F "prompt=$LONG_PROMPT" \
  -F "salesRegion=日本（Japan）" \
  -F "language=日语（Japanese）" \
  -F "platform=Rakuten" \
  -F "aPlusType=高级 A+（1460 × 600）" \
  -F "generateMobileAPlus=true" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"

IMAGE_URL="$(python3 - "$RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 3, payload
assert payload["videos"] == [], payload
assert "已调用 suite" in payload["message"], payload
assert "日本（Japan）" in payload["message"], payload
assert "日语（Japanese）" in payload["message"], payload
assert "Rakuten" in payload["message"], payload
assert "高级 A+（1460 × 600）" in payload["message"], payload
assert "手机 A+" in payload["message"], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["skill", "image"], payload
assert payload["plan"]["selected_skill"] == "suite", payload
assert "路由：suite → image" == payload["planSummary"], payload
assert "suite Skill" in payload["plan"]["intent"], payload
assert "已提供商品参考图" in payload["plan"]["asset_understanding"], payload
print(payload["images"][0])
PY
)"

LISTING_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=listing" \
  -F "conversationId=smoke-listing-session" \
  -F "creationMode=agent" \
  -F "generationCount=2" \
  -F "prompt=生成 Amazon Listing 文案和商品套图，商品是不锈钢保温杯，20 oz" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$LISTING_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
listing = payload["listing"]
keywords = listing["keywords"]
assert len(payload["images"]) == 2, payload
assert payload["videos"] == [], payload
assert len(listing["title"]) <= 75, payload
assert len(listing["bulletPoints"]) == 5, payload
assert [len(keywords[key]) for key in ["core", "highWeight", "title", "bullet", "description", "backend"]] == [2, 3, 3, 6, 3, 3], payload
assert len({word.lower() for values in keywords.values() for word in values}) == 20, payload
assert payload["plan"]["selected_skill"] == "listing", payload
assert payload["planSummary"] == "路由：listing → copy + suite → image", payload
assert "Listing 文案与 2 张商品套图已生成" in payload["message"], payload
PY

AMAZON_SCENE_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-amazon-scene-session" \
  -F "creationMode=agent" \
  -F "generationCount=2" \
  -F "prompt=生成两张亚马逊场景图，展示真实厨房使用环境" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$AMAZON_SCENE_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 2, payload
assert payload["plan"]["selected_skill"] == "amazon-scene", payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["skill", "image"], payload
assert "已调用 amazon-scene" in payload["message"], payload
PY

CHINA_MAIN_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-china-main-session" \
  -F "creationMode=agent" \
  -F "generationCount=2" \
  -F "prompt=生成两张淘宝商品主图，突出新品促销" \
  -F "salesRegion=中国（China）" \
  -F "language=中文（Chinese）" \
  -F "platform=淘宝" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$CHINA_MAIN_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 2, payload
assert payload["plan"]["selected_skill"] == "china-main-image", payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["skill", "image"], payload
assert "已调用 china-main-image" in payload["message"], payload
PY

CHINA_SEEDING_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-china-seeding-session" \
  -F "creationMode=agent" \
  -F "generationCount=8" \
  -F "prompt=为一款米白色桌面收纳盒生成八张国内种草组图" \
  -F "salesRegion=中国（China）" \
  -F "language=中文（Chinese）" \
  -F "platform=小红书" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$CHINA_SEEDING_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 8, payload
assert payload["plan"]["selected_skill"] == "china-seeding", payload
assert "未提供素材" in payload["plan"]["asset_understanding"], payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["skill", "image"], payload
assert "已调用 china-seeding" in payload["message"], payload
PY

WHITE_BACKGROUND_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "conversationId=smoke-white-background-session" \
  -F "creationMode=agent" \
  -F "generationCount=2" \
  -F "prompt=把商品抠图换成纯白背景，生成两张白底图" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=Amazon" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$WHITE_BACKGROUND_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert len(payload["images"]) == 2, payload
assert payload["plan"]["selected_skill"] == "white-background", payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["skill", "image"], payload
assert "已调用 white-background" in payload["message"], payload
PY

SELLING_POINT_CONFLICT_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=china-main-image" \
  -F "conversationId=smoke-selling-point-conflict-session" \
  -F "creationMode=agent" \
  -F "generationCount=1" \
  -F "prompt=生成一张淘宝商品卖点图" \
  -F "salesRegion=中国（China）" \
  -F "language=中文（Chinese）" \
  -F "platform=淘宝" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$SELLING_POINT_CONFLICT_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["plan"]["selected_skill"] == "selling-points", payload
assert len(payload["images"]) == 1, payload
PY

MAIN_IMAGE_BACKGROUND_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=white-background" \
  -F "conversationId=smoke-main-image-background-session" \
  -F "creationMode=agent" \
  -F "generationCount=1" \
  -F "prompt=生成一张淘宝商品主图，背景使用纯白色" \
  -F "salesRegion=中国（China）" \
  -F "language=中文（Chinese）" \
  -F "platform=淘宝" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
python3 - "$MAIN_IMAGE_BACKGROUND_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["plan"]["selected_skill"] == "china-main-image", payload
assert len(payload["images"]) == 1, payload
PY

curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=suite" \
  -F "conversationId=smoke-image-session" \
  -F "prompt=沿用刚才的设置再生成一组" \
  -F "salesRegion=日本（Japan）" \
  -F "language=日语（Japanese）" \
  -F "platform=Rakuten" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent" >/dev/null

python3 - "$MEMORY" <<'PY'
import json
import pathlib
import sys

files = list(pathlib.Path(sys.argv[1]).glob("*.json"))
assert files, "agent memory was not persisted"
payloads = [json.loads(path.read_text()) for path in files]
assert any(item["Summary"] for item in payloads), payloads
assert all(len(item["RecentTurns"]) <= 3 for item in payloads), payloads
PY

TOO_MANY_STATUS="$(curl --silent --output /dev/null --write-out "%{http_code}" \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=suite" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"
[[ "$TOO_MANY_STATUS" == "400" ]]

INVALID_COUNT_STATUS="$(curl --silent --output /dev/null --write-out "%{http_code}" \
  -H "Authorization: Bearer smoke-token" \
  -F "creationMode=image" \
  -F "generationCount=9" \
  -F "prompt=生成商品图" \
  "http://127.0.0.1:$PORT/v1/agent")"
[[ "$INVALID_COUNT_STATUS" == "400" ]]

curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  "http://127.0.0.1:$PORT$IMAGE_URL" >"$OUTPUT/downloaded.png"

VIDEO_RESPONSE="$(curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  -F "skillId=video-replica" \
  -F "conversationId=smoke-video-session" \
  -F "creationMode=video" \
  -F "prompt=生成一条竖屏商品展示短片" \
  -F "salesRegion=美国（United States）" \
  -F "language=英语（English）" \
  -F "platform=TikTok Shop" \
  -F "images=@$INPUT;type=image/png" \
  "http://127.0.0.1:$PORT/v1/agent")"

VIDEO_URL="$(python3 - "$VIDEO_RESPONSE" <<'PY'
import json
import sys

payload = json.loads(sys.argv[1])
assert payload["images"] == [], payload
assert len(payload["videos"]) == 1, payload
assert [step["tool"] for step in payload["plan"]["steps"]] == ["video"], payload
assert "video" in payload["planSummary"], payload
assert "商品短视频" in payload["plan"]["intent"], payload
assert "已提供商品参考图" in payload["plan"]["asset_understanding"], payload
print(payload["videos"][0])
PY
)"

curl --fail --silent \
  -H "Authorization: Bearer smoke-token" \
  "http://127.0.0.1:$PORT$VIDEO_URL" >"$OUTPUT/downloaded.mp4"

python3 - "$OUTPUT/downloaded.png" "$OUTPUT/downloaded.mp4" <<'PY'
import pathlib
import sys

assert pathlib.Path(sys.argv[1]).read_bytes().startswith(b"\x89PNG\r\n\x1a\n")
assert pathlib.Path(sys.argv[2]).read_bytes()[4:12] == b"ftypmp42"
print("Shopick.Api smoke test passed: all installed skills, automatic routing, new-skill conflict priority, intent, asset understanding, memory compaction, raw-image/video/respond routes, limits, and downloads verified")
PY
