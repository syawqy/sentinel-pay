PORT ?= 8825
E2E_BASE_URL ?= https://sentinel.syawqy.my.id

.PHONY: up down test run logs ps smoke e2e clean

up: ## Build images and start api + PostgreSQL + Redis + Jaeger (API on http://localhost:8825)
	docker compose up --build -d

down: ## Stop and remove containers (keeps the database volume)
	docker compose down

test: ## Run the full test suite (Testcontainers PostgreSQL + Redis, WireMock.Net)
	dotnet test

run: ## Run the API on this machine (needs PostgreSQL + Redis reachable)
	dotnet run --project src/SentinelPay.Api

logs: ## Tail application logs
	docker compose logs -f api

ps: ## Show container status
	docker compose ps

smoke: ## Start the stack, wait until it answers, then exercise the idempotency flow
	docker compose up --build -d
	@echo "Waiting for the API on 127.0.0.1:$(PORT) ..."
	@until curl -fsS http://127.0.0.1:$(PORT)/health > /dev/null 2>&1; do sleep 2; done
	@KEY=smoke-$(shell date +%s); \
	curl -fsS -X POST http://127.0.0.1:$(PORT)/api/webhooks -H 'Content-Type: application/json' -d '{"url":"http://127.0.0.1:8825/sandbox/webhook","secret":"sentinel-sandbox-secret"}' > /dev/null; \
	echo "--- POST /api/payments (first call) ---"; \
	curl -fsS -X POST http://127.0.0.1:$(PORT)/api/payments -H 'Content-Type: application/json' -H "Idempotency-Key: $$KEY" -d '{"amount":42.50,"currency":"USD","description":"smoke order"}'; echo; \
	echo "--- POST /api/payments (same key again -> replay) ---"; \
	curl -fsS -X POST http://127.0.0.1:$(PORT)/api/payments -H 'Content-Type: application/json' -H "Idempotency-Key: $$KEY" -d '{"amount":42.50,"currency":"USD","description":"smoke order"}'; echo; \
	echo "--- outbox ---"; \
	curl -fsS "http://127.0.0.1:$(PORT)/api/outbox?limit=5"

e2e: ## End-to-end flow against the deployed web app (public URL)
	E2E_BASE_URL=$${E2E_BASE_URL:-$(E2E_BASE_URL)} dotnet test --filter FullyQualifiedName~IntegrationTests.E2E