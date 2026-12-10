# MedAcc — Medical Treatment & Accountability Tracker

Full-stack web application for tracking patient medication schedules, adherence proofs, and missed-dose alerts (**KTU T120B165**).  
Built with an **ASP.NET Core 10 REST API**, **PostgreSQL 16**, **NGINX**, and an **Expo Web (React + TypeScript)** client.

---

## Project Structure

- `api/` — ASP.NET Core 10 REST API, EF Core models, JWT + Refresh Token + TOTP 2FA auth, background reminder service
- `client/` — Expo Web (Expo Router + React + TypeScript) frontend
- `nginx/` — NGINX reverse proxy & production static web Dockerfile
- `postman/` — Automated API test collection ([MedicalTracker_Lab1_Lab2.postman_collection.json](postman/MedicalTracker_Lab1_Lab2.postman_collection.json))
- `api-spec.yaml` — OpenAPI 3.0.3 specification
- `docker-compose.yml` — Multi-container setup (`api`, `db`, `nginx`)

---

## Quick Start

### Run Full Stack with Docker
```bash
docker compose up -d --build
```
- **Web App & API Gateway:** `http://localhost:8080`
- **Live OpenAPI JSON:** `http://localhost:8080/openapi/v1.json`

### Local Frontend Development (Hot Reload)
```bash
cd client
npm install
npx expo start --web
```
*(Opens at `http://localhost:8081` and connects to the Docker API at `http://localhost:8080`.)*

### Azure / Production Deployment
Copy [azure.env.example](azure.env.example) to `.env`, set `HTTP_PORT=80`, `ASPNETCORE_ENVIRONMENT=Production`, `POSTGRES_PASSWORD`, and `JWT_KEY`, then run:
```bash
docker compose up -d --build
```

---

## Seeded Demo Accounts (Password: `Password123!`)

| Role | Username | Full Name |
| :--- | :--- | :--- |
| **Doctor** | `dr.kazlauskas` | Dr. Jonas Kazlauskas |
| **Patient** | `petras.jonaitis` | Petras Jonaitis |
| **Buddy** | `ruta.jonaitiene` | Rūta Jonaitienė |
| **Admin** | `admin` | Sistemos Administratorius |
