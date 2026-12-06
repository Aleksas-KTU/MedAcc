# Medical Treatment & Accountability Tracker — API & Architecture Documentation
**Course:** Web Applications Engineering (*Saityno taikomųjų programų projektavimas*, T120B165)  
**Author:** Aleksas Muliuolis (KTU Faculty of Informatics)

---

## 1. Quick Start & Running the Environment

The entire backend stack (`PostgreSQL 16`, `.NET 10 Web API`, and `NGINX` reverse proxy) runs in isolated Docker containers orchestrated via [docker-compose.yml](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/docker-compose.yml):

```bash
cd saitynai_projektas
docker compose up --build -d
```

- **API Gateway (NGINX):** `http://localhost:8080`
- **OpenAPI v3 Specification:** `http://localhost:8080/openapi/v1.json`
- **PostgreSQL Database:** `localhost:5432` (`Database=postgres`, `Username=postgres`, `Password=mysecretpassword`)
- **Postman Collection:** Import [MedicalTracker_Lab1_Lab2.postman_collection.json](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/postman/MedicalTracker_Lab1_Lab2.postman_collection.json) into Postman and click **Run Collection** to execute all 27 automated Lab 1 & Lab 2 tests in ~3 seconds.

---

## 2. Database Schema (`agents/db.sql`) & Seeded Test Accounts

On startup, [DbInitializer.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Data/DbInitializer.cs) ensures the exact PostgreSQL schema from [agents/db.sql](file:///c:/Users/aleks/Desktop/Saitynai/agents/db.sql) is created (`status_enum`, `reminder_type_enum`, and all 11 tables) and seeds **5–12 realistic medical records per table**.

### Seeded Credentials (Password for all accounts: `Password123!`)
| Role | Username | Full Name | User ID | Assigned Patient IDs |
| :--- | :--- | :--- | :---: | :---: |
| **Doctor** | `dr.kazlauskas` | Dr. Jonas Kazlauskas | `1` | `1`, `2` |
| **Doctor** | `dr.petrauskiene` | Dr. Asta Petrauskienė | `2` | `3`, `4` |
| **Doctor** | `dr.vaitkus` | Dr. Tomas Vaitkus | `3` | `1`, `5` |
| **Patient** | `petras.jonaitis` | Petras Jonaitis | `4` | `1` (Self) |
| **Patient** | `ona.vaitkute` | Ona Vaitkutė | `5` | `2` (Self) |
| **Patient** | `lukas.vasiliauskas` | Lukas Vasiliauskas | `6` | `3` (Self) |
| **Patient** | `gabija.kavaliauskaite` | Gabija Kavaliauskaitė | `7` | `4` (Self) |
| **Patient** | `marius.jankauskas` | Marius Jankauskas | `8` | `5` (Self) |
| **Buddy** | `ruta.jonaitiene` | Rūta Jonaitienė | `9` | `1`, `4` |
| **Buddy** | `mantas.vaitkus` | Mantas Vaitkus | `10` | `2`, `5` |
| **Buddy** | `egle.vasiliauskiene` | Eglė Vasiliauskienė | `11` | `3` |
| **Admin** | `admin` | Sistemos Administratorius | `12` | All (`1`–`5`) |

---

## 3. Lab 1 Compliance & OpenAPI Endpoint Reference

### 3.1. Domain Object Hierarchy (1-to-Many Chain without User Table or 1-to-1 Links)
- **Primary 3-Object Chain:** `Condition` (1) $\rightarrow$ `Course_of_treatment` (Many) $\rightarrow$ `Action` (Many) $\rightarrow$ `Comment` (Many)
- **Extended 4-Object Chain:** `Patient` (1) $\rightarrow$ `Condition` (Many) $\rightarrow$ `Course_of_treatment` (Many) $\rightarrow$ `Action` (Many)

Example 3-object hierarchical endpoints:
- `GET /api/conditions/{conditionId}/treatments/{treatmentId}/actions`
- `POST /api/conditions/{conditionId}/treatments/{treatmentId}/actions`
- `GET /api/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}`
- `PUT /api/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}`
- `DELETE /api/conditions/{conditionId}/treatments/{treatmentId}/actions/{actionId}`

### 3.2. Full CRUD + LIST Endpoints Summary
| Domain Object | Controller | Endpoints (`GET`, `GET/{id}`, `POST`, `PUT/{id}`, `DELETE/{id}`) | Query Filters & Pagination |
| :--- | :--- | :--- | :--- |
| **Condition** | [ConditionsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/ConditionsController.cs) | `/api/conditions`<br>`/api/patients/{patientId}/conditions` | `?page=1&pageSize=10&status=Active&search=...` |
| **Course_of_treatment** | [TreatmentsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/TreatmentsController.cs) | `/api/treatments`<br>`/api/conditions/{conditionId}/treatments` | `?page=1&pageSize=10&status=Active&isProofRequired=true&search=...` |
| **Action** | [ActionsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/ActionsController.cs) | `/api/actions`<br>`/api/conditions/{conditionId}/treatments/{treatmentId}/actions` | `?page=1&pageSize=10&completed=false&drugId=1&fromDate=...&toDate=...` |
| **Drug** | [DrugsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/DrugsController.cs) | `/api/drugs` | `?page=1&pageSize=10&search=...` |
| **Comment** | [CommentsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/CommentsController.cs) | `/api/comments`<br>`/api/actions/{actionId}/comments` | `?page=1&pageSize=10&search=...` |
| **Patient** | [PatientsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/PatientsController.cs) | `/api/patients`<br>`/api/patients/{patientId}/dashboard` | `?page=1&pageSize=10&sex=Male&minAge=20&maxAge=80&search=...` |
| **Proof** | [ProofsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/ProofsController.cs) | `/api/proofs`<br>`/api/actions/{actionId}/proof` | `?page=1&pageSize=10` |
| **Reminder** | [RemindersController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/RemindersController.cs) | `/api/reminders`<br>`/api/actions/{actionId}/reminders` | `?page=1&pageSize=10&type=DoseTime&isSent=false&isCancelled=false` |

### 3.3. Composite Multi-Entity Resource (`GET /api/patients/{patientId}/dashboard`)
Implemented in [PatientsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/PatientsController.cs#L129-L266). Combines data from `User`, `Patient`, `Patient_Doctors`, `Patient_Buddies`, `Condition`, `Course_of_treatment`, `Action`, `Drug`, `Proof`, and `Reminder` to compute adherence percentage, active conditions/treatments, upcoming/overdue doses, and pending reminders.

---

## 4. Lab 2 Compliance — JWT Authentication, Refresh Strategy & Role/ID Security

1. **JWT Structure & Signing ([JwtTokenService.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Services/JwtTokenService.cs#L58-L108)):**
   - **Algorithm:** `HS256` (`SecurityAlgorithms.HmacSha256`) signed with symmetric key from `Jwt:Key`.
   - **Claims:** `sub` (User ID), `unique_name` (`User_name`), `name` (`Name`), `role` (`Doctor`, `Patient`, `Buddy`, `Admin`), `patient_id`, `jti` (unique token ID), `iat`, `exp`.
   - **Transport:** Returned in JSON body (`accessToken`, `refreshToken`) **AND** set as `HttpOnly`, `Secure`, `SameSite=Strict` cookies ([JwtTokenService.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Services/JwtTokenService.cs#L186-L210)). Accepted from `Authorization: Bearer <token>` header or `access_token` cookie ([Program.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Program.cs#L95-L103)).
2. **Token Refresh & Logout Revocation:**
   - Access tokens expire in **15 minutes**; Refresh tokens expire in **7 days**.
   - `POST /api/auth/refresh` validates and rotates the Refresh Token (`IsRevoked = true`, `ReplacedByToken = newToken`).
   - `POST /api/auth/logout` revokes the user's Refresh Tokens and adds the Access Token's `jti` to the server-side revocation list ([Program.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Program.cs#L105-L115)), immediately rejecting any subsequent requests using the logged-out JWT with `401 Unauthorized`.
3. **Role-Based & Ownership/Relationship Authorization ([PatientAccessService.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/Services/PatientAccessService.cs)):**
   - **Role protection:** Only `Doctor` (and `Admin`) can create/update/delete `Drug`s, `Condition`s, `Course_of_treatment`s, and schedule `Action`s.
   - **Relationship protection (`Patient_Doctors`, `Patient_Buddies`, `Patient.User_Id`):** A `Patient` can only view/complete their own records; a `Doctor` or `Buddy` can only view/manage patients explicitly assigned to them in `Patient_Doctors` / `Patient_Buddies`.
   - **Comment Author ID protection ([CommentsController.cs](file:///c:/Users/aleks/Desktop/Saitynai/saitynai_projektas/api/controllers/CommentsController.cs#L244-L253)):** A user cannot edit (`PUT`) or delete (`DELETE`) another user's comment (`403 Forbidden`).
