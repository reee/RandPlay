#!/usr/bin/env bash
# 构建 Arch Linux 包（功能规格 §11）：生成源码压缩包与 PKGBUILD，再交给 makepkg。
#
# 用法：bash packaging/arch/build.sh [--dirty]
#   --dirty  用当前工作树（含未提交改动）打包；默认只打包已提交的 HEAD。
#
# 依赖：base-devel（makepkg、tar）、git、dotnet-sdk（构建时）、sha256sum。
# 产物：dist/arch/randplay-<版本>-1-<arch>.pkg.tar.zst（中间目录 work/ 打包后删除）。
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repo_root=$(cd -- "$script_dir/../.." && pwd)

usage() {
  cat <<'EOF'
用法: packaging/arch/build.sh [--dirty]

  --dirty   用当前工作树（含未提交改动）打包；默认只打包已提交的 HEAD。
EOF
}

allow_dirty=false
while (($# > 0)); do
  case "$1" in
    --dirty) allow_dirty=true ;;
    -h|--help) usage; exit 0 ;;
    *) echo "未知参数：$1" >&2; usage >&2; exit 2 ;;
  esac
  shift
done

for tool in git makepkg sha256sum tar; do
  command -v "$tool" >/dev/null 2>&1 || { echo "缺少命令：$tool" >&2; exit 1; }
done

if [ "$(id -u)" -eq 0 ]; then
  echo "makepkg 不能以 root 运行。" >&2
  exit 1
fi

# 版本号唯一来源（功能规格 FR-12.1）。
version=$(sed -n 's:.*<Version>[[:space:]]*\([^<[:space:]]*\)[[:space:]]*</Version>.*:\1:p' \
  "$repo_root/Directory.Build.props" | head -n 1)
[ -n "$version" ] || { echo "无法从 Directory.Build.props 读取 <Version>。" >&2; exit 1; }

dist_dir="$repo_root/dist/arch"
work_dir="$dist_dir/work"
source_name="randplay-$version.tar.gz"

rm -rf "$work_dir"
mkdir -p "$work_dir"

if [ "$allow_dirty" = true ]; then
  echo "使用当前工作树打包（包含未提交改动）..."
  tar --exclude-vcs \
      --exclude='./dist' \
      --exclude='./TestResults' \
      --exclude='*/bin' \
      --exclude='*/obj' \
      --transform="s,^\./,randplay-$version/," \
      -czf "$work_dir/$source_name" -C "$repo_root" .
else
  # 仅工作区权限位差异不算脏：包由 HEAD 生成，chmod 不影响包内容。
  if [ -n "$(git -C "$repo_root" -c core.fileMode=false status --porcelain)" ]; then
    echo "工作区有未提交的改动。先提交，或用 --dirty 打包当前工作树。" >&2
    exit 1
  fi

  git -C "$repo_root" archive --format=tar.gz \
    --prefix="randplay-$version/" \
    --output="$work_dir/$source_name" HEAD
fi

desktop_file="$script_dir/randplay.desktop"
icon_file="$script_dir/randplay.png"
for file in "$desktop_file" "$icon_file"; do
  [ -f "$file" ] || { echo "缺少文件：$file" >&2; exit 1; }
done
cp "$desktop_file" "$icon_file" "$work_dir/"

sha256() { sha256sum "$1" | cut -d' ' -f1; }

sed -e "s/@PKGVER@/$version/g" \
    -e "s/@SHA256_SOURCE@/$(sha256 "$work_dir/$source_name")/g" \
    -e "s/@SHA256_DESKTOP@/$(sha256 "$desktop_file")/g" \
    -e "s/@SHA256_ICON@/$(sha256 "$icon_file")/g" \
    "$script_dir/PKGBUILD.in" > "$work_dir/PKGBUILD"

echo "在 $work_dir 运行 makepkg ..."
(cd "$work_dir" && makepkg --force)

package=$(find "$work_dir" -maxdepth 1 -name '*.pkg.tar.*' ! -name '*.sig' -print -quit)
if [ -z "$package" ]; then
  # 用户的 makepkg.conf 可能设置了 PKGDEST，包会落在别处。
  while IFS= read -r candidate; do
    if [ -f "$candidate" ]; then
      package=$candidate
      break
    fi
  done < <(cd "$work_dir" && makepkg --packagelist | grep -v '\.sig$' || true)
  [ -n "$package" ] || { echo "makepkg 没有产出包。" >&2; exit 1; }
fi

package_name=$(basename "$package")
mv -f "$package" "$dist_dir/$package_name"
rm -rf "$work_dir"

echo "完成：$dist_dir/$package_name"
echo "安装：sudo pacman -U '$dist_dir/$package_name'"
