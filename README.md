# Library — Modular Monolith (.NET 10)

نظام إدارة مكتبة كامل: الكتب والنسخ، الاستعارة والإرجاع والغرامات، المشتريات، الموجود والناقص، الأعضاء، والموظفين والمشرفين.
مبني بأسلوب **Modular Monolith**: تطبيق واحد بيتنشر (deploy) مرة واحدة، بس جواه موديولز منفصلة بحدود واضحة، فلو احتجنا بعدين نفصل موديول لـ microservice يبقى سهل.

## الموديولز

| Module | مسؤول عن إيه | Schema |
|---|---|---|
| **Staff** | موظفين المكتبة: مدير، مشرف قسم، أمين مكتبة | `staff` |
| **Members** | أعضاء المكتبة، نوع الاشتراك (طالب/عادي/مميز)، الإيقاف والتجديد | `members` |
| **Catalog** | الأقسام ومشرف كل قسم، الكتب، النسخ الفعلية، تقرير الموجود والناقص | `catalog` |
| **Circulation** | الاستعارة، الإرجاع، التجديد، الكتب المتأخرة والمفقودة، الغرامات | `circulation` |
| **Acquisitions** | أوامر الشراء (اللي اتشترى)، ومقترحات الشراء من الناقص | `acquisitions` |

### هل كل قسم ليه مشرف؟
في المكتبات الحقيقية غالبًا أيوه، والهيكل المستخدم هنا:
- **Director (مدير المكتبة)**: مسؤول عن المكتبة كلها، ويقدر يشرف على أي قسم ويعمل أوامر شراء.
- **SectionSupervisor (مشرف قسم)**: رئيس قسم أو أكتر (علوم، أدب، أطفال...). كل قسم ليه **مشرف واحد بالكتير**، والمشرف الواحد ممكن يمسك أكتر من قسم (ده الطبيعي في المكتبات الصغيرة).
- **Librarian (أمين مكتبة)**: بيشتغل على الكاونتر، بيسلّم ويستلم الكتب، **مش مسموح له** يشرف على قسم أو يعمل أوامر شراء.

### الأعضاء ونوع الاشتراك (Strategy pattern)
| النوع | أقصى عدد كتب مع العضو | مدة الاستعارة | عدد مرات التجديد |
|---|---|---|---|
| Student | 3 | 14 يوم | 1 |
| Regular | 5 | 14 يوم | 2 |
| Premium | 10 | 21 يوم | 3 |

الغرامات في `appsettings.json` → `Circulation`: ‏5 جنيه عن كل يوم تأخير، و300 للنسخة المفقودة، والعضو اللي عليه أكتر من 50 جنيه غرامات مايقدرش يستعير.

## قواعد المعمارية (والـ tests بتفرضها)
```
src/
  Library.Api/            ← Host: بيجمع الموديولز، فيه exception handling و health checks و OpenAPI
  Library.Shared/         ← Shared kernel: الـ exceptions، Guard، event bus، تسجيل الـ DbContext
  Modules/<Name>/
    Library.Modules.<Name>.Contracts/   ← الحاجة الوحيدة اللي الموديولز التانية تشوفها
    Library.Modules.<Name>/
      Domain/          ← Entities و aggregates فيها الـ business rules
      Application/     ← use cases (services) و DTOs
      Infrastructure/  ← DbContext و migrations
      <Name>Module.cs  ← النوع الوحيد اللي public: AddXModule() و MapXModule()
tests/
  Library.ArchitectureTests/  ← بيفشل لو موديول اعتمد على الـ internals بتاعة موديول تاني
  Library.IntegrationTests/   ← سيناريوهات كاملة عن طريق HTTP
```

1. موديول **ممنوع** يعمل reference لموديول تاني، **مسموح بس** بالـ `Contracts` بتاعته.
2. كل موديول ليه **DbContext و schema و migrations لوحده**، ومفيش foreign key بين موديولين، بس IDs.
3. كل الكلاسات `internal` ما عدا كلاس التسجيل.
4. التواصل بين الموديولز بطريقتين:
   - **Sync** عن طريق facade: ‏`ICatalogModuleApi` و `IMembersModuleApi` و `IStaffModuleApi`.
   - **Async** عن طريق integration events: لما أمر الشراء يوصل، Acquisitions بينشر `PurchaseOrderReceivedIntegrationEvent`، وCatalog بيضيف النسخ الجديدة للرفوف.

### Design patterns المستخدمة
| Pattern | فين |
|---|---|
| Aggregate / Rich domain model | `Loan` و `Book` و `PurchaseOrder`: القواعد جوه الـ entity، والـ setters كلها `private` |
| Factory method | `Loan.Open` و `Member.Register` و `Book.Create` ... |
| State machine | `PurchaseOrder`: ‏Draft → Ordered → Received / Cancelled، وكمان حالات `BookCopy` |
| Strategy | `ILoanPolicy` (لكل نوع اشتراك) و `IFineCalculator` |
| Facade | `I*ModuleApi` في الـ Contracts |
| Observer / Mediator | `IEventBus` و `IIntegrationEventHandler<T>` |
| Unit of Work | الـ DbContext بتاع كل موديول |
| Options pattern | `CirculationOptions` مع validation وقت التشغيل |
| Compensating action | لو حفظ الـ loan فشل، النسخة بترجع Available |

## التشغيل

### من Visual Studio
افتحي `Library.sln`، خلّي `Library.Api` هو الـ startup project، ودوسي F5. لازم يكون فيه SQL Server شغال على جهازك (الـ instance الافتراضي `localhost`، أو شغّليه بـ Docker، شوفي تحت). الـ connection string موجود في `appsettings.Development.json`، وبيستخدم Windows Authentication. الداتابيز `Library` بتتعمل أوتوماتيك أول مرة.

### بـ Docker (التطبيق كله)
```bash
docker compose up --build -d
```
- الـ API docs: http://localhost:8080/scalar/v1
- Health: http://localhost:8080/health/live و http://localhost:8080/health/ready

### SQL Server بس (في Docker)، والـ API من Visual Studio أو CLI
```bash
docker compose up -d sqlserver
```
بعدها غيّري `ConnectionStrings:Library` في user-secrets لـ `Server=localhost,1433;Database=Library;User Id=sa;Password=Library_Dev#2026;TrustServerCertificate=True`.
```bash
dotnet run --project src/Library.Api
```

### داتا وهمية للتجربة
1. شغّلي الـ API (بيعمل الـ migrations أوتوماتيك أول مرة):
```powershell
dotnet run --project src/Library.Api --launch-profile http
```
2. في terminal تاني، املي الداتا (بتتخطى لو الداتا موجودة):
```powershell
./scripts/seed.ps1
```
3. افتحي http://localhost:5080/scalar/v1 وجرّبي الـ endpoints.

### التيستات
```bash
dotnet test --solution Library.sln
```
التيستات مش محتاجة Docker، لأنها بتستخدم SQLite in-memory وساعة وهمية (`FakeTimeProvider`) عشان تختبر التأخير.

### Migration جديدة
```bash
dotnet tool restore
```
```bash
dotnet ef migrations add <Name> --project src/Modules/Catalog/Library.Modules.Catalog --startup-project src/Library.Api --context CatalogDbContext --output-dir Infrastructure/Migrations
```

## DevOps
- **Dockerfile** على مرحلتين (multi-stage): restore بيتعمله cache، والـ image النهائية بتشتغل non-root، والـ logs بصيغة JSON.
- **docker-compose**: ‏SQL Server بـ healthcheck، والـ API مش بيبدأ غير لما الداتابيز تبقى جاهزة، والـ migrations بتتطبق أوتوماتيك.
- **GitHub Actions** (`.github/workflows/ci.yml`): build (الـ warnings بتتعامل كـ errors)، بعدين tests، بعدين check إن الـ migrations متطابقة مع الموديل، بعدين `docker compose up` و smoke test على `/health/ready`، وأخيرًا push للـ image على GHCR من `main`.
- **Central Package Management** (`Directory.Packages.props`) و `global.json` و local tool manifest لـ `dotnet-ef`: كله versions ثابتة عشان كل build يطلع زي اللي قبله.

### خطوات DevOps الجاية للتعلم
1. ارفعي الريبو على GitHub وتابعي الـ CI وهو شغال.
2. Kubernetes: اكتبي Deployment و Service، واستخدمي `/health/live` و `/health/ready` كـ liveness و readiness probes.
3. Observability: ‏OpenTelemetry (traces و metrics) مع Prometheus و Grafana.
4. Outbox pattern للـ events، و Authentication (JWT) بدل ما الـ `staffId` يتبعت في الـ body.
