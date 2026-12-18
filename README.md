# PayLink
PayLink - Digital Wallet and Bill Payment System

## Run

Requires Docker.

```bash
cp .env.example .env        # PowerShell: Copy-Item .env.example .env
docker compose up --build
```

- Health: http://localhost:8080/health
- Database connection: http://localhost:8080/health/db
