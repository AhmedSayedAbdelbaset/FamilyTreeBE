# FamilyTreeBE

Backend لموقع شجرة العائلة. مبني بـ .NET 8 Web API، و EF Core، و SQL Server.

## المرحلة الأولى
- الشجرة بتمشي على خط الأب بس (ذكور). كل شخص ليه أب واحد، ما عدا أول الشجرة.
- ينفع يبقى فيه أكتر من عيلة. العيلة بتتعرف باسمها ومكانها مع بعض، عشان عيلتين ممكن يبقى ليهم نفس الاسم.
- الدخول من غير باسورد: الشخص بيكتب اسمه رباعي واسم عيلته (`POST /api/identify`).
- الأسماء بتتقارن بعد توحيد الكتابة، فـ "عبد الباسط" زي "عبدالباسط"، و "أحمد" زي "احمد"، و "ة" زي "ه"، و "ى" زي "ي".

## الهيكل
| المشروع | المحتوى |
|---|---|
| `src/FamilyTree.Domain` | الكيانات `Family` و `Person`، و `NameNormalizer` |
| `src/FamilyTree.Application` | الخدمات والـ DTOs ومنطق البحث بالاسم الرباعي |
| `src/FamilyTree.Infrastructure` | `DbContext` والـ migrations |
| `src/FamilyTree.Api` | الـ controllers ومعالجة الأخطاء والـ CORS |
| `tests/FamilyTree.Tests` | اختبارات xUnit على SQLite in-memory |

## التشغيل
محتاج .NET 8 SDK و SQL Server LocalDB.

```powershell
dotnet run --project src/FamilyTree.Api --launch-profile http
```

- الـ API بيشتغل على `http://localhost:5175`، والـ Swagger على `http://localhost:5175/swagger`.
- في الـ Development، الـ migrations بتتطبق لوحدها أول ما الـ API يشتغل.
- الـ connection string موجود في `appsettings.json` تحت `ConnectionStrings:FamilyTree`.

```powershell
dotnet test
```

## الـ API
| Method | Path | الوظيفة |
|---|---|---|
| POST | `/api/identify` | يدوّر على الشخص باسمه الرباعي جوه العيلة |
| GET | `/api/families?name=` | البحث عن عيلة بالاسم |
| POST | `/api/families` | إضافة عيلة بسلسلة الأسماء، من الجد الأكبر لحد الشخص |
| GET | `/api/families/{id}/tree` | كل أفراد العيلة في list واحدة |
| POST | `/api/families/{id}/root-father` | إضافة أب فوق أول الشجرة |
| POST | `/api/persons` | إضافة ابن |
| POST | `/api/persons/{id}/lineage` | إضافة سلسلة أبناء تحت شخص |
| PUT | `/api/persons/{id}` | تعديل شخص |
| DELETE | `/api/persons/{id}` | حذف شخص (لازم ميكونش ليه أولاد) |

## الحسابات وتسجيل الدخول (المرحلة 2 - تاسك 1)
- الحسابات مبنية على ASP.NET Core Identity، ومعاها JWT.
- الـ **access token** صلاحيته 15 دقيقة، وبيتبعت في الـ header بالشكل ده: `Authorization: Bearer ...`.
- الـ **refresh token** صلاحيته 30 يوم. متخزن في cookie اسمه `ft_refresh`، والـ cookie ده `httpOnly` ومتقفل على `/api/auth` بس. بيتغيّر مع كل refresh، ولو توكن قديم اتبعت تاني، كل جلسات اليوزر بتتقفل.
- لازم اليوزر يأكد إيميله قبل أول دخول.
- الحساب بيتقفل 10 دقايق بعد 5 محاولات دخول غلط.
- الـ endpoints بتاعة `/api/auth` عليها rate limit: 20 طلب في الدقيقة لكل IP.
- **الإيميلات في التطوير** مش بتتبعت فعلًا. بتتكتب في الـ log بتاع الـ API، ومنها تاخد لينك التأكيد أو لينك تغيير الباسورد.

| Method | Path | الوظيفة |
|---|---|---|
| GET | `/api/auth/providers` | هل Google مفعّل (`googleClientId`) |
| POST | `/api/auth/register` | حساب جديد، ويبعت إيميل تأكيد |
| POST | `/api/auth/confirm-email` | تأكيد الإيميل، وبعدها يسجّل دخول على طول |
| POST | `/api/auth/resend-confirmation` | يبعت لينك تأكيد جديد |
| POST | `/api/auth/login` | دخول بالإيميل والباسورد |
| POST | `/api/auth/google` | دخول بالـ ID token اللي جاي من Google |
| POST | `/api/auth/refresh` | access token جديد من الـ cookie |
| POST | `/api/auth/logout` | خروج، ويلغي الـ refresh token |
| POST | `/api/auth/forgot-password` | يبعت لينك تغيير الباسورد |
| POST | `/api/auth/reset-password` | باسورد جديد من اللينك |
| GET | `/api/auth/me` | بيانات اليوزر الحالي (محتاج token) |

### الإعدادات
| المفتاح | ملاحظة |
|---|---|
| `Jwt:Key` | 32 حرف على الأقل. فيه مفتاح للتطوير بس في `appsettings.Development.json`، وفي الـ production لازم يتحط من environment variable أو secret |
| `App:FrontendUrl` | بيتبني منه اللينكات اللي في الإيميلات (`http://localhost:4300`) |
| `Google:ClientId` | لو فاضي، الدخول بـ Google بيتقفل وزراره بيختفي من الفرونت |

### إزاي تفعّل الدخول بـ Google
1. ادخل على [Google Cloud Console](https://console.cloud.google.com/)، واعمل project جديد.
2. من **APIs & Services ← OAuth consent screen** اختار External، واكتب اسم التطبيق وإيميلك.
3. من **APIs & Services ← Credentials ← Create credentials ← OAuth client ID** اختار **Web application**.
4. في **Authorized JavaScript origins** ضيف `http://localhost:4300`، ومش محتاج redirect URI.
5. انسخ الـ Client ID وحطه في `Google:ClientId`. أحسن تحطه بـ user-secrets:
   ```powershell
   dotnet user-secrets set "Google:ClientId" "<client-id>" --project src/FamilyTree.Api
   ```

## Migration جديد
```powershell
dotnet ef migrations add <Name> -p src/FamilyTree.Infrastructure -s src/FamilyTree.Api -o Persistence/Migrations
```
