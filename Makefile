# Pinned to the Viam API version recorded in Viam.Api.csproj (ViamApiVersion), kept in sync by the
# update-protos workflow, so the generated protos match what ApiInfo.ApiVersion reports.
API_REF := $(shell grep -oE '<ViamApiVersion>[^<]+</ViamApiVersion>' src/Viam.Api/Viam.Api.csproj | sed -E 's/<[^>]+>//g')

buf:
	rm -rf src/Viam.Api/Protos
	buf generate buf.build/viamrobotics/api:$(API_REF) --path app,common,component,module,provisioning,robot,service,stream,tagger
	# opentelemetry is an imported dependency (not one of the api module's own files), so it can't be
	# pinned via --path on a specific api commit; its trace protos are stable, so generate from latest.
	buf generate buf.build/viamrobotics/api --path opentelemetry --include-imports --template buf.gen.otel.yaml
	buf generate buf.build/viamrobotics/goutils --template buf.gen.rpc.yaml

format:
	dotnet format Viam.Net.Sdk.Core.sln --exclude "**/Protos/**"

# The examples target net10.0 and net11.0, so `dotnet run` needs one picked, e.g. `make run_core_client EXAMPLE_FRAMEWORK=net10.0`.
EXAMPLE_FRAMEWORK ?= net11.0

run_core_client:
	dotnet run --framework $(EXAMPLE_FRAMEWORK) --project examples/Simple/Client http://localhost:8080

run_core_client_web:
	dotnet run --framework $(EXAMPLE_FRAMEWORK) --project examples/SimpleWeb/Client http://localhost:8080

run_core_client_auth:
	dotnet run --framework $(EXAMPLE_FRAMEWORK) --project examples/SimpleAuth/Client http://localhost:8080

# The libviam_rust_utils native library the WebRTC dialer uses, from https://github.com/viamrobotics/rust-utils
# (the same release assets the Python SDK bundles). Pass a tag to pin one, e.g. `make update_rust_utils RUST_UTILS_VERSION=v0.6.2`.
RUST_UTILS_VERSION ?= latest
RUST_UTILS_REPO := https://github.com/viamrobotics/rust-utils
RUST_UTILS_DIR := src/Viam.Client/runtimes
# <.NET runtime identifier>=<rust-utils release asset>
RUST_UTILS_TARGETS := \
	linux-x64=libviam_rust_utils-linux_x86_64.so \
	linux-arm64=libviam_rust_utils-linux_aarch64.so \
	linux-arm=libviam_rust_utils-linux_armv6l.so \
	linux-musl-x64=libviam_rust_utils-musllinux_x86_64.so \
	linux-musl-arm64=libviam_rust_utils-musllinux_aarch64.so \
	linux-musl-arm=libviam_rust_utils-musllinux_armv7l.so \
	osx-x64=libviam_rust_utils-macosx_x86_64.dylib \
	osx-arm64=libviam_rust_utils-macosx_arm64.dylib \
	win-x64=libviam_rust_utils-windows_x86_64.dll

update_rust_utils:
	@set -e; \
	version="$(RUST_UTILS_VERSION)"; \
	if [ "$$version" = latest ]; then \
		version=$$(curl -fsSI -o /dev/null -w '%{redirect_url}' $(RUST_UTILS_REPO)/releases/latest | sed 's|.*/tag/||'); \
		[ -n "$$version" ] || { echo "Could not find the latest rust-utils release" >&2; exit 1; }; \
	fi; \
	echo "Downloading rust-utils $$version"; \
	for target in $(RUST_UTILS_TARGETS); do \
		rid=$${target%%=*}; asset=$${target#*=}; \
		dest="$(RUST_UTILS_DIR)/$$rid/native/libviam_rust_utils.$${asset##*.}"; \
		echo "  $$rid <- $$asset"; \
		mkdir -p "$$(dirname "$$dest")"; \
		curl -fsSL --retry 5 --retry-all-errors --retry-delay 2 --remove-on-error -o "$$dest.download" \
			"$(RUST_UTILS_REPO)/releases/download/$$version/$$asset"; \
		mv -f "$$dest.download" "$$dest"; \
	done; \
	echo "$$version" > $(RUST_UTILS_DIR)/VERSION
