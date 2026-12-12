"""Фиксированное окружение собственного native-эксперимента."""
from pathlib import Path
import os
ROOT=Path(__file__).resolve().parent

def build_env() -> dict[str,str]:
    env=os.environ.copy()
    env.update(GOROOT=str(ROOT/'toolchain/go'),GOPATH=str(ROOT/'gopath'),GOMODCACHE=str(ROOT/'gomodcache'),GOCACHE=str(ROOT/'gocache'),GOTMPDIR=str(ROOT/'tmp'),GOTOOLCHAIN='local',GOENV='off',GOWORK='off',GOPROXY='https://proxy.golang.org',GOSUMDB='sum.golang.org',GOVCS='*:off',GOOS='darwin',GOARCH='arm64',CGO_ENABLED='1',CC='/Library/Developer/CommandLineTools/usr/bin/clang',SDKROOT='/Library/Developer/CommandLineTools/SDKs/MacOSX.sdk',GOMAXPROCS='2',GOMEMLIMIT='1536MiB',GOFLAGS='-mod=readonly -p=2')
    return env
