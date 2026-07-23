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

run_core_client:
	dotnet run --project examples/Simple/Client http://localhost:8080

run_core_client_web:
	dotnet run --project examples/SimpleWeb/Client http://localhost:8080

run_core_client_auth:
	dotnet run --project examples/SimpleAuth/Client http://localhost:8080

run_core_client_webrtc_auth:
	dotnet run --project examples/SimpleWebRTCAuth/Client http://localhost:8080
