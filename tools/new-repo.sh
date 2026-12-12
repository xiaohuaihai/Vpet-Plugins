#!/usr/bin/env bash
# 在 GitHub 上新建仓库，并可选地把当前目录推上去。
# 用法:
#   ./tools/new-repo.sh <仓库名> [private|public] [描述]
# 例:
#   ./tools/new-repo.sh my-mod public "VPet 插件：xxx"
#
# 依赖：git（凭据管理器已存 GitHub 令牌）、curl、jq
set -euo pipefail

REPO_NAME="${1:-}"
VISIBILITY="${2:-private}"
DESC="${3:-}"

if [ -z "$REPO_NAME" ]; then
  echo "用法: $0 <仓库名> [private|public] [描述]" >&2
  exit 1
fi

PRIVATE=true
[ "$VISIBILITY" = "public" ] && PRIVATE=false

# 从凭据管理器现取令牌，不落盘、不写死。前提是之前 push 过、GCM 已授权。
TOKEN=$(printf 'protocol=https\nhost=github.com\n\n' \
  | git credential fill 2>/dev/null | sed -n 's/^password=//p')
if [ -z "$TOKEN" ]; then
  echo "取不到 GitHub 令牌。先在任意仓库跑一次 git push 完成浏览器授权。" >&2
  exit 1
fi

OWNER=$(curl -s -H "Authorization: Bearer $TOKEN" https://api.github.com/user | jq -r '.login')
if [ -z "$OWNER" ] || [ "$OWNER" = "null" ]; then
  echo "令牌失效或网络不通。" >&2
  exit 1
fi

echo "身份: $OWNER   准备创建: $REPO_NAME ($VISIBILITY)"

RESP=$(curl -s -X POST \
  -H "Authorization: Bearer $TOKEN" \
  -H "Accept: application/vnd.github+json" \
  https://api.github.com/user/repos \
  -d "{\"name\":\"$REPO_NAME\",\"private\":$PRIVATE,\"description\":\"$DESC\",\"auto_init\":false}")

URL=$(printf '%s' "$RESP" | jq -r '.html_url // empty')
if [ -z "$URL" ]; then
  DETAIL=$(printf '%s' "$RESP" | jq -r '
    (.message // "未知错误")
    + (if ((.errors // []) | length) > 0
       then ": " + ([.errors[] | if type == "object" then (.message // .code // tostring) else tostring end] | join(", "))
       else "" end)')
  echo "创建失败 — $DETAIL" >&2
  exit 1
fi

echo "已创建: $URL"
echo "远程地址: https://github.com/$OWNER/$REPO_NAME.git"

# 若当前目录是 git 仓库且还没有 origin，顺手接上并推送
if git rev-parse --git-dir >/dev/null 2>&1; then
  if git remote get-url origin >/dev/null 2>&1; then
    echo "注意: 当前目录已有 origin，未改动。手动设置:"
    echo "  git remote set-url origin https://github.com/$OWNER/$REPO_NAME.git"
  else
    git remote add origin "https://github.com/$OWNER/$REPO_NAME.git"
    echo "已添加 origin"
    BRANCH=$(git rev-parse --abbrev-ref HEAD)
    if [ "$(git rev-list --count HEAD 2>/dev/null || echo 0)" -gt 0 ]; then
      git push -u origin "$BRANCH"
      echo "已推送 $BRANCH"
    else
      echo "当前仓库还没有提交，先 commit 再 git push -u origin $BRANCH"
    fi
  fi
else
  echo "当前目录不是 git 仓库，仅创建了远程仓库。"
fi
