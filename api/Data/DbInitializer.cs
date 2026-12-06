using Api.Models;
using Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public static class DbInitializer
{
    /// <summary>
    /// Exact SQL schema from agents/db.sql, wrapped in idempotent DO/IF NOT EXISTS blocks
    /// so it initializes cleanly whether the Postgres container is fresh or reused.
    /// </summary>
    private const string SchemaSql = """
        DROP TABLE IF EXISTS "TodoItems" CASCADE;

        DO $$ BEGIN
            CREATE TYPE status_enum AS ENUM ('Active', 'Resolved');
        EXCEPTION
            WHEN duplicate_object THEN null;
        END $$;

        DO $$ BEGIN
            CREATE TYPE reminder_type_enum AS ENUM (
                'PreDose',
                'DoseTime',
                'PatientFollowUp',
                'BuddyAlert',
                'DoctorAlert'
            );
        EXCEPTION
            WHEN duplicate_object THEN null;
        END $$;

        CREATE TABLE IF NOT EXISTS "User" (
            "Id" SERIAL PRIMARY KEY,
            "User_name" VARCHAR(255) NOT NULL UNIQUE,
            "Password" VARCHAR(255) NOT NULL,
            "Name" VARCHAR(255) NOT NULL
        );

        CREATE TABLE IF NOT EXISTS "Patient" (
            "Id" SERIAL PRIMARY KEY,
            "User_Id" INT NOT NULL UNIQUE REFERENCES "User"("Id") ON DELETE CASCADE,
            "Notes" TEXT,
            "Age" INT,
            "Weight" DECIMAL(5,2),
            "Sex" VARCHAR(50),
            "Height" DECIMAL(5,2)
        );

        CREATE TABLE IF NOT EXISTS "Patient_Doctors" (
            "Patient_Id" INT NOT NULL REFERENCES "Patient"("Id") ON DELETE CASCADE,
            "Doctor_Id" INT NOT NULL REFERENCES "User"("Id") ON DELETE CASCADE,
            PRIMARY KEY ("Patient_Id", "Doctor_Id")
        );

        CREATE TABLE IF NOT EXISTS "Patient_Buddies" (
            "Patient_Id" INT NOT NULL REFERENCES "Patient"("Id") ON DELETE CASCADE,
            "Buddy_Id" INT NOT NULL REFERENCES "User"("Id") ON DELETE CASCADE,
            PRIMARY KEY ("Patient_Id", "Buddy_Id")
        );

        CREATE TABLE IF NOT EXISTS "Condition" (
            "Id" SERIAL PRIMARY KEY,
            "Patient_Id" INT NOT NULL REFERENCES "Patient"("Id") ON DELETE CASCADE,
            "Name" VARCHAR(255) NOT NULL,
            "Note" TEXT,
            "Status" status_enum NOT NULL DEFAULT 'Active'
        );

        CREATE TABLE IF NOT EXISTS "Course_of_treatment" (
            "Id" SERIAL PRIMARY KEY,
            "Condition_Id" INT NOT NULL REFERENCES "Condition"("Id") ON DELETE CASCADE,
            "Name" VARCHAR(255) NOT NULL,
            "Note" TEXT,
            "Status" status_enum NOT NULL DEFAULT 'Active',
            "StartDate" TIMESTAMP NOT NULL,
            "EndDate" TIMESTAMP,
            "Is_Proof_Required" BOOLEAN NOT NULL DEFAULT FALSE
        );

        CREATE TABLE IF NOT EXISTS "Drug" (
            "Id" SERIAL PRIMARY KEY,
            "Name" VARCHAR(255) NOT NULL,
            "MakeUp" TEXT
        );

        CREATE TABLE IF NOT EXISTS "Action" (
            "Id" SERIAL PRIMARY KEY,
            "Course_of_treatment_Id" INT NOT NULL REFERENCES "Course_of_treatment"("Id") ON DELETE CASCADE,
            "Drug_Id" INT REFERENCES "Drug"("Id") ON DELETE SET NULL,
            "Date" TIMESTAMP NOT NULL,
            "Completed" BOOLEAN NOT NULL DEFAULT FALSE,
            "Instruction" TEXT
        );

        CREATE TABLE IF NOT EXISTS "Comment" (
            "Id" SERIAL PRIMARY KEY,
            "Action_Id" INT NOT NULL REFERENCES "Action"("Id") ON DELETE CASCADE,
            "TextComent" TEXT NOT NULL,
            "Date" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
        );

        CREATE TABLE IF NOT EXISTS "Proof" (
            "Id" SERIAL PRIMARY KEY,
            "Action_Id" INT NOT NULL UNIQUE REFERENCES "Action"("Id") ON DELETE CASCADE,
            "FotoProof" VARCHAR(512) NOT NULL
        );

        CREATE TABLE IF NOT EXISTS "Reminder" (
            "Id" SERIAL PRIMARY KEY,
            "Action_Id" INT NOT NULL REFERENCES "Action"("Id") ON DELETE CASCADE,
            "Recipient_User_Id" INT NOT NULL REFERENCES "User"("Id") ON DELETE CASCADE,
            "Target_Time" TIMESTAMP NOT NULL,
            "Type" reminder_type_enum NOT NULL,
            "Is_Sent" BOOLEAN NOT NULL DEFAULT FALSE,
            "Is_Cancelled" BOOLEAN NOT NULL DEFAULT FALSE,
            "Sent_At" TIMESTAMP
        );
        """;

    public static async Task InitializeAndSeedAsync(AppDbContext db, ILogger logger)
    {
        if (db.Database.IsRelational())
        {
            await db.Database.ExecuteSqlRawAsync(SchemaSql);
            if (db.Database.GetDbConnection() is Npgsql.NpgsqlConnection npgsqlConn)
            {
                if (npgsqlConn.State != System.Data.ConnectionState.Open)
                {
                    await npgsqlConn.OpenAsync();
                }
                await npgsqlConn.ReloadTypesAsync();
            }
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        if (await db.Users.AnyAsync() && await db.Conditions.AnyAsync() && await db.Actions.AnyAsync())
        {
            logger.LogInformation("Database already contains complete seeded records. Skipping seed.");
            return;
        }

        if (db.Database.IsRelational() && await db.Users.AnyAsync())
        {
            logger.LogInformation("Detected incomplete seed state; resetting tables before full seed...");
            await db.Database.ExecuteSqlRawAsync("""
                TRUNCATE TABLE "Reminder", "Proof", "Comment", "Action", "Drug", "Course_of_treatment", "Condition", "Patient_Buddies", "Patient_Doctors", "Patient", "User" RESTART IDENTITY CASCADE;
                """);
        }

        logger.LogInformation("Seeding PostgreSQL database with meaningful medical records (Lab 1 & Lab 2)...");

        // 1. Seed Users (3 Doctors, 5 Patients, 3 Buddies, 1 Admin = 12 Users)
        var drKazlauskas = new UserEntity
        {
            UserName = "dr.kazlauskas",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Doctor),
            Name = "Dr. Jonas Kazlauskas"
        };
        var drPetrauskiene = new UserEntity
        {
            UserName = "dr.petrauskiene",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Doctor),
            Name = "Dr. Asta Petrauskienė"
        };
        var drVaitkus = new UserEntity
        {
            UserName = "dr.vaitkus",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Doctor),
            Name = "Dr. Tomas Vaitkus"
        };

        var patPetras = new UserEntity
        {
            UserName = "petras.jonaitis",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Patient),
            Name = "Petras Jonaitis"
        };
        var patOna = new UserEntity
        {
            UserName = "ona.vaitkute",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Patient),
            Name = "Ona Vaitkutė"
        };
        var patLukas = new UserEntity
        {
            UserName = "lukas.vasiliauskas",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Patient),
            Name = "Lukas Vasiliauskas"
        };
        var patGabija = new UserEntity
        {
            UserName = "gabija.kavaliauskaite",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Patient),
            Name = "Gabija Kavaliauskaitė"
        };
        var patMarius = new UserEntity
        {
            UserName = "marius.jankauskas",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Patient),
            Name = "Marius Jankauskas"
        };

        var budRuta = new UserEntity
        {
            UserName = "ruta.jonaitiene",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Buddy),
            Name = "Rūta Jonaitienė"
        };
        var budMantas = new UserEntity
        {
            UserName = "mantas.vaitkus",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Buddy),
            Name = "Mantas Vaitkus"
        };
        var budEgle = new UserEntity
        {
            UserName = "egle.vasiliauskiene",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Buddy),
            Name = "Eglė Vasiliauskienė"
        };

        var adminUser = new UserEntity
        {
            UserName = "admin",
            Password = PasswordAndRoleHelper.HashPasswordWithRole("Password123!", AppRoles.Admin),
            Name = "Sistemos Administratorius"
        };

        db.Users.AddRange(
            drKazlauskas, drPetrauskiene, drVaitkus,
            patPetras, patOna, patLukas, patGabija, patMarius,
            budRuta, budMantas, budEgle, adminUser);
        await db.SaveChangesAsync();

        // 2. Seed Patients (5 Patients)
        var patient1 = new PatientEntity
        {
            UserId = patPetras.Id,
            Notes = "Pacientas serga pirmine arterine hipertenzija ir dislipidemija. Rekomenduojama matuoti AKS ryte ir vakare.",
            Age = 64,
            Weight = 86.50m,
            Sex = "Male",
            Height = 178.00m
        };
        var patient2 = new PatientEntity
        {
            UserId = patOna.Id,
            Notes = "2 tipo cukrinis diabetas, diagnozuotas prieš 4 metus. Stebima glikemija nevalgius.",
            Age = 58,
            Weight = 74.20m,
            Sex = "Female",
            Height = 165.00m
        };
        var patient3 = new PatientEntity
        {
            UserId = patLukas.Id,
            Notes = "Alerginė bronchinė astma, fizinio krūvio provokuojami bronchų spazmai.",
            Age = 29,
            Weight = 79.00m,
            Sex = "Male",
            Height = 183.00m
        };
        var patient4 = new PatientEntity
        {
            UserId = patGabija.Id,
            Notes = "Gastroezofaginio refliukso liga (GERL), paskirtas protonų siurblio inhibitorių kursas.",
            Age = 35,
            Weight = 62.40m,
            Sex = "Female",
            Height = 170.00m
        };
        var patient5 = new PatientEntity
        {
            UserId = patMarius.Id,
            Notes = "Kombinuota arterinė hipertenzija ir metabolinis sindromas. Būtina griežta vaistų vartojimo kontrolė.",
            Age = 51,
            Weight = 94.80m,
            Sex = "Male",
            Height = 180.00m
        };

        db.Patients.AddRange(patient1, patient2, patient3, patient4, patient5);
        await db.SaveChangesAsync();

        // 3. Seed Patient_Doctors (7 relationships)
        db.PatientDoctors.AddRange(
            new PatientDoctorEntity { PatientId = patient1.Id, DoctorId = drKazlauskas.Id },
            new PatientDoctorEntity { PatientId = patient2.Id, DoctorId = drKazlauskas.Id },
            new PatientDoctorEntity { PatientId = patient5.Id, DoctorId = drKazlauskas.Id },
            new PatientDoctorEntity { PatientId = patient3.Id, DoctorId = drPetrauskiene.Id },
            new PatientDoctorEntity { PatientId = patient4.Id, DoctorId = drPetrauskiene.Id },
            new PatientDoctorEntity { PatientId = patient5.Id, DoctorId = drVaitkus.Id },
            new PatientDoctorEntity { PatientId = patient1.Id, DoctorId = drVaitkus.Id }
        );

        // 4. Seed Patient_Buddies (5 relationships)
        db.PatientBuddies.AddRange(
            new PatientBuddyEntity { PatientId = patient1.Id, BuddyId = budRuta.Id },
            new PatientBuddyEntity { PatientId = patient2.Id, BuddyId = budMantas.Id },
            new PatientBuddyEntity { PatientId = patient3.Id, BuddyId = budEgle.Id },
            new PatientBuddyEntity { PatientId = patient4.Id, BuddyId = budRuta.Id },
            new PatientBuddyEntity { PatientId = patient5.Id, BuddyId = budMantas.Id }
        );
        await db.SaveChangesAsync();

        // 5. Seed Drugs (6 meaningful drugs)
        var drugLisinopril = new DrugEntity
        {
            Name = "Lisinoprilis Actavis 10 mg",
            MakeUp = "Veiklioji medžiaga: lizinoprilis (10 mg). Pagalbinės medžiagos: manitolis, kalcio-vandenilio fosfatas dihidratas, kukurūzų krakmolas, magnio stearatas."
        };
        var drugMetformin = new DrugEntity
        {
            Name = "Metforminas Teva 850 mg",
            MakeUp = "Veiklioji medžiaga: metformino hidrochloridas (850 mg). Pagalbinės medžiagos: povidonas K30, koloidinis bevandenis silicio dioksidas, hipromeliozė."
        };
        var drugSalbutamol = new DrugEntity
        {
            Name = "Ventolin (Salbutamolis) 100 mcg/dozėje",
            MakeUp = "Veiklioji medžiaga: salbutamolio sulfatas (100 mikrogramų vienoje įkvėpimo dozėje). Propelentas: norfluranas (HFA 134a)."
        };
        var drugAtorvastatin = new DrugEntity
        {
            Name = "Atorvastatinas Krka 20 mg",
            MakeUp = "Veiklioji medžiaga: atorvastatino kalcio druska (20 mg). Pagalbinės medžiagos: laktozė monohidratas, mikrokristalinė celiuliozė, kalcio karbonatas."
        };
        var drugOmeprazole = new DrugEntity
        {
            Name = "Omeprazolis Sandoz 20 mg",
            MakeUp = "Veiklioji medžiaga: omeprazolas (20 mg skrandyje neirioje kapsulėje). Pagalbinės medžiagos: sacharozės sferos, hipromeliozės ftalatas."
        };
        var drugCetirizine = new DrugEntity
        {
            Name = "Cetirizinas Hexal 10 mg",
            MakeUp = "Veiklioji medžiaga: cetirizino dihidrochloridas (10 mg). Pagalbinės medžiagos: laktozė monohidratas, mikrokristalinė celiuliozė, titano dioksidas."
        };

        db.Drugs.AddRange(drugLisinopril, drugMetformin, drugSalbutamol, drugAtorvastatin, drugOmeprazole, drugCetirizine);
        await db.SaveChangesAsync();

        // 6. Seed Conditions (6 meaningful conditions across patients)
        var condHypertension = new ConditionEntity
        {
            PatientId = patient1.Id,
            Name = "Pirminė arterinė hipertenzija (TLK-10: I10)",
            Note = "Antrojo laipsnio arterinė hipertenzija, tikslinis AKS < 130/80 mmHg.",
            Status = StatusEnum.Active
        };
        var condDyslipidemia = new ConditionEntity
        {
            PatientId = patient1.Id,
            Name = "Hipercholesterolemija ir mišri dislipidemija (TLK-10: E78.2)",
            Note = "Padidėjęs MTL cholesterolio kiekis kraujo plazmoje (4.2 mmol/l).",
            Status = StatusEnum.Active
        };
        var condDiabetes = new ConditionEntity
        {
            PatientId = patient2.Id,
            Name = "2 tipo cukrinis diabetas be komplikacijų (TLK-10: E11.9)",
            Note = "HbA1c 7.1%, paskirta peroralinė hipoglikeminė terapija ir mitybos korekcija.",
            Status = StatusEnum.Active
        };
        var condAsthma = new ConditionEntity
        {
            PatientId = patient3.Id,
            Name = "Alerginė persistuojanti bronchinė astma (TLK-10: J45.0)",
            Note = "Reikalinga kontroliuojanti ir simptomus malšinanti inhaliacinė terapija.",
            Status = StatusEnum.Active
        };
        var condGerd = new ConditionEntity
        {
            PatientId = patient4.Id,
            Name = "Gastroezofaginio refliukso liga su ezofagitu (TLK-10: K21.0)",
            Note = "8 savaičių rūgštingumą mažinantis gydymo kursas.",
            Status = StatusEnum.Active
        };
        var condRhinitis = new ConditionEntity
        {
            PatientId = patient5.Id,
            Name = "Ūminis sezoninis alerginis rinitas (TLK-10: J30.1)",
            Note = "Simptomai visiškai išnyko po antihistamininio gydymo kurso.",
            Status = StatusEnum.Resolved
        };
        var condBronchitis = new ConditionEntity
        {
            PatientId = patient1.Id,
            Name = "Ūminis bronchitas (TLK-10: J20.9)",
            Note = "Pilnai išgydytas po 7 dienų kurso.",
            Status = StatusEnum.Resolved
        };

        db.Conditions.AddRange(condHypertension, condDyslipidemia, condDiabetes, condAsthma, condGerd, condRhinitis, condBronchitis);
        await db.SaveChangesAsync();

        // 7. Seed Courses of Treatment (6 meaningful courses of treatment)
        var baseDate = new DateTime(2026, 11, 10, 8, 0, 0);

        var treatHypertension = new CourseOfTreatmentEntity
        {
            ConditionId = condHypertension.Id,
            Name = "Antihipertenzinis rytinis kursas (Lisinoprilis 10mg)",
            Note = "Gerti po 1 tabletę kiekvieną rytą 8:00 val. užgeriant stikline vandens. Privaloma įkelti pakuotės nuotrauką.",
            Status = StatusEnum.Active,
            StartDate = baseDate,
            EndDate = baseDate.AddMonths(3),
            IsProofRequired = true
        };
        var treatStatins = new CourseOfTreatmentEntity
        {
            ConditionId = condDyslipidemia.Id,
            Name = "Cholesterolio mažinimo kursas (Atorvastatinas 20mg)",
            Note = "Gerti po 1 tabletę vakare 20:00 val. nepriklausomai nuo valgio.",
            Status = StatusEnum.Active,
            StartDate = baseDate,
            EndDate = baseDate.AddMonths(6),
            IsProofRequired = false
        };
        var treatDiabetes = new CourseOfTreatmentEntity
        {
            ConditionId = condDiabetes.Id,
            Name = "Glikemijos kontrolės kursas (Metforminas 850mg 2x/d.)",
            Note = "Vartoti po 1 tabletę ryte ir vakare valgio metu. Būtina vaisto pakuotės nuotrauka.",
            Status = StatusEnum.Active,
            StartDate = baseDate,
            EndDate = baseDate.AddMonths(4),
            IsProofRequired = true
        };
        var treatAsthma = new CourseOfTreatmentEntity
        {
            ConditionId = condAsthma.Id,
            Name = "Bronchodilatacinis inhaliacijų kursas (Ventolin)",
            Note = "1-2 įpurškimai ryte ir prieš didesnį fizinį krūvį.",
            Status = StatusEnum.Active,
            StartDate = baseDate,
            EndDate = baseDate.AddMonths(2),
            IsProofRequired = true
        };
        var treatGerd = new CourseOfTreatmentEntity
        {
            ConditionId = condGerd.Id,
            Name = "Skrandžio rūgštingumo mažinimo kursas (Omeprazolis 20mg)",
            Note = "Gerti 1 kapsulę 30 min. prieš pusryčius.",
            Status = StatusEnum.Active,
            StartDate = baseDate,
            EndDate = baseDate.AddMonths(2),
            IsProofRequired = false
        };
        var treatRhinitis = new CourseOfTreatmentEntity
        {
            ConditionId = condRhinitis.Id,
            Name = "Antihistamininis kursas (Cetirizinas 10mg)",
            Note = "14 dienų kursas alergijos simptomams malšinti (baigtas).",
            Status = StatusEnum.Resolved,
            StartDate = baseDate.AddDays(-20),
            EndDate = baseDate.AddDays(-6),
            IsProofRequired = false
        };

        db.CoursesOfTreatment.AddRange(treatHypertension, treatStatins, treatDiabetes, treatAsthma, treatGerd, treatRhinitis);
        await db.SaveChangesAsync();

        // 8. Seed Actions (10 scheduled medication actions across treatments)
        var act1 = new ActionEntity
        {
            CourseOfTreatmentId = treatHypertension.Id,
            DrugId = drugLisinopril.Id,
            Date = new DateTime(2026, 11, 15, 8, 0, 0),
            Completed = true,
            Instruction = "Išgerti 1 tabletę Lisinoprilis 10 mg po pusryčių ir pamatuoti kraujospūdį."
        };
        var act2 = new ActionEntity
        {
            CourseOfTreatmentId = treatHypertension.Id,
            DrugId = drugLisinopril.Id,
            Date = new DateTime(2026, 11, 16, 8, 0, 0),
            Completed = true,
            Instruction = "Išgerti 1 tabletę Lisinoprilis 10 mg ryte 08:00 val."
        };
        var act3 = new ActionEntity
        {
            CourseOfTreatmentId = treatHypertension.Id,
            DrugId = drugLisinopril.Id,
            Date = new DateTime(2026, 11, 17, 8, 0, 0),
            Completed = false,
            Instruction = "Išgerti 1 tabletę Lisinoprilis 10 mg ryte 08:00 val. ir įkelti pakuotės nuotrauką."
        };
        var act4 = new ActionEntity
        {
            CourseOfTreatmentId = treatStatins.Id,
            DrugId = drugAtorvastatin.Id,
            Date = new DateTime(2026, 11, 15, 20, 0, 0),
            Completed = true,
            Instruction = "Išgerti 1 tabletę Atorvastatinas 20 mg vakare prieš miegą."
        };
        var act5 = new ActionEntity
        {
            CourseOfTreatmentId = treatDiabetes.Id,
            DrugId = drugMetformin.Id,
            Date = new DateTime(2026, 11, 15, 8, 30, 0),
            Completed = true,
            Instruction = "Išgerti 1 tabletę Metforminas 850 mg pusryčių metu."
        };
        var act6 = new ActionEntity
        {
            CourseOfTreatmentId = treatDiabetes.Id,
            DrugId = drugMetformin.Id,
            Date = new DateTime(2026, 11, 16, 8, 30, 0),
            Completed = false,
            Instruction = "Išgerti 1 tabletę Metforminas 850 mg pusryčių metu (reikalingas nuotraukos įrodymas)."
        };
        var act7 = new ActionEntity
        {
            CourseOfTreatmentId = treatAsthma.Id,
            DrugId = drugSalbutamol.Id,
            Date = new DateTime(2026, 11, 15, 9, 0, 0),
            Completed = true,
            Instruction = "Atlikti 1 Ventolin įpurškimą į kvėpavimo takus ryte."
        };
        var act8 = new ActionEntity
        {
            CourseOfTreatmentId = treatGerd.Id,
            DrugId = drugOmeprazole.Id,
            Date = new DateTime(2026, 11, 16, 7, 30, 0),
            Completed = true,
            Instruction = "Išgerti 1 kapsulę Omeprazolis 20 mg 30 min. prieš pusryčius."
        };
        var act9 = new ActionEntity
        {
            CourseOfTreatmentId = treatRhinitis.Id,
            DrugId = drugCetirizine.Id,
            Date = new DateTime(2026, 11, 1, 21, 0, 0),
            Completed = true,
            Instruction = "Išgerti 1 tabletę Cetirizinas 10 mg vakare."
        };
        var act10 = new ActionEntity
        {
            CourseOfTreatmentId = treatStatins.Id,
            DrugId = drugAtorvastatin.Id,
            Date = new DateTime(2026, 11, 16, 20, 0, 0),
            Completed = false,
            Instruction = "Išgerti 1 tabletę Atorvastatinas 20 mg vakare 20:00 val."
        };

        db.Actions.AddRange(act1, act2, act3, act4, act5, act6, act7, act8, act9, act10);
        await db.SaveChangesAsync();

        // 9. Seed Comments (6 meaningful comments with author tracking)
        db.Comments.AddRange(
            new CommentEntity
            {
                ActionId = act1.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    patPetras.Id, patPetras.Name,
                    "Vaistas išgertas laiku 08:02 val. Rytinis kraujospūdis 126/78 mmHg, jaučiuosi puikiai."),
                Date = new DateTime(2026, 11, 15, 8, 5, 0)
            },
            new CommentEntity
            {
                ActionId = act1.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    drKazlauskas.Id, drKazlauskas.Name,
                    "Puikūs arterinio kraujospūdžio rodikliai, tęskite Lisinoprilis 10 mg vartojimą pagal grafiką."),
                Date = new DateTime(2026, 11, 15, 10, 15, 0)
            },
            new CommentEntity
            {
                ActionId = act2.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    patPetras.Id, patPetras.Name,
                    "Rytinė dozė suvartota kartu su stikline vandens, nuotrauka pridėta."),
                Date = new DateTime(2026, 11, 16, 8, 3, 0)
            },
            new CommentEntity
            {
                ActionId = act5.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    patOna.Id, patOna.Name,
                    "Metforminas išgertas pusryčių metu. Gliukozės kiekis kraujyje 5.8 mmol/l."),
                Date = new DateTime(2026, 11, 15, 8, 35, 0)
            },
            new CommentEntity
            {
                ActionId = act6.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    budMantas.Id, budMantas.Name,
                    "Paskambinau mamai priminti apie rytinę Metformino dozę, pažadėjo išgerti per 15 minučių."),
                Date = new DateTime(2026, 11, 16, 9, 0, 0)
            },
            new CommentEntity
            {
                ActionId = act7.Id,
                TextComent = PasswordAndRoleHelper.FormatCommentWithAuthor(
                    patLukas.Id, patLukas.Name,
                    "Inhaliacija atlikta prieš rytinę treniruotę, dusulio simptomų nebuvo."),
                Date = new DateTime(2026, 11, 15, 9, 10, 0)
            }
        );
        await db.SaveChangesAsync();

        // 10. Seed Proofs (5 meaningful photo proofs)
        db.Proofs.AddRange(
            new ProofEntity
            {
                ActionId = act1.Id,
                FotoProof = "https://saitynaistorage.blob.core.windows.net/proofs/patient1-act1-lisinopril-20261115.jpg"
            },
            new ProofEntity
            {
                ActionId = act2.Id,
                FotoProof = "https://saitynaistorage.blob.core.windows.net/proofs/patient1-act2-lisinopril-20261116.jpg"
            },
            new ProofEntity
            {
                ActionId = act4.Id,
                FotoProof = "https://saitynaistorage.blob.core.windows.net/proofs/patient1-act4-atorvastatin-20261115.jpg"
            },
            new ProofEntity
            {
                ActionId = act5.Id,
                FotoProof = "https://saitynaistorage.blob.core.windows.net/proofs/patient2-act5-metformin-20261115.jpg"
            },
            new ProofEntity
            {
                ActionId = act7.Id,
                FotoProof = "https://saitynaistorage.blob.core.windows.net/proofs/patient3-act7-ventolin-20261115.jpg"
            }
        );
        await db.SaveChangesAsync();

        // 11. Seed Reminders (8 meaningful reminders covering all 5 enum types)
        db.Reminders.AddRange(
            new ReminderEntity
            {
                ActionId = act1.Id,
                RecipientUserId = patPetras.Id,
                TargetTime = new DateTime(2026, 11, 15, 7, 30, 0),
                Type = ReminderTypeEnum.PreDose,
                IsSent = true,
                IsCancelled = false,
                SentAt = new DateTime(2026, 11, 15, 7, 30, 2)
            },
            new ReminderEntity
            {
                ActionId = act1.Id,
                RecipientUserId = patPetras.Id,
                TargetTime = new DateTime(2026, 11, 15, 8, 0, 0),
                Type = ReminderTypeEnum.DoseTime,
                IsSent = true,
                IsCancelled = false,
                SentAt = new DateTime(2026, 11, 15, 8, 0, 1)
            },
            new ReminderEntity
            {
                ActionId = act1.Id,
                RecipientUserId = budRuta.Id,
                TargetTime = new DateTime(2026, 11, 15, 9, 0, 0),
                Type = ReminderTypeEnum.BuddyAlert,
                IsSent = false,
                IsCancelled = true, // Cancelled because patient completed dose on time
                SentAt = null
            },
            new ReminderEntity
            {
                ActionId = act6.Id,
                RecipientUserId = patOna.Id,
                TargetTime = new DateTime(2026, 11, 16, 8, 45, 0),
                Type = ReminderTypeEnum.PatientFollowUp,
                IsSent = true,
                IsCancelled = false,
                SentAt = new DateTime(2026, 11, 16, 8, 45, 5)
            },
            new ReminderEntity
            {
                ActionId = act6.Id,
                RecipientUserId = budMantas.Id,
                TargetTime = new DateTime(2026, 11, 16, 9, 0, 0),
                Type = ReminderTypeEnum.BuddyAlert,
                IsSent = true,
                IsCancelled = false,
                SentAt = new DateTime(2026, 11, 16, 9, 0, 3)
            },
            new ReminderEntity
            {
                ActionId = act6.Id,
                RecipientUserId = drKazlauskas.Id,
                TargetTime = new DateTime(2026, 11, 16, 10, 0, 0),
                Type = ReminderTypeEnum.DoctorAlert,
                IsSent = true,
                IsCancelled = false,
                SentAt = new DateTime(2026, 11, 16, 10, 0, 2)
            },
            new ReminderEntity
            {
                ActionId = act3.Id,
                RecipientUserId = patPetras.Id,
                TargetTime = new DateTime(2026, 11, 17, 7, 30, 0),
                Type = ReminderTypeEnum.PreDose,
                IsSent = false,
                IsCancelled = false,
                SentAt = null
            },
            new ReminderEntity
            {
                ActionId = act3.Id,
                RecipientUserId = patPetras.Id,
                TargetTime = new DateTime(2026, 11, 17, 8, 0, 0),
                Type = ReminderTypeEnum.DoseTime,
                IsSent = false,
                IsCancelled = false,
                SentAt = null
            }
        );
        await db.SaveChangesAsync();

        logger.LogInformation("Database seeding completed successfully.");
    }
}
