# סדר בבית

מערכת לניהול משימות הבית שחוזרות לפי תדירות. מגדירים פעם אחת מה צריך לקרות ובאיזו תדירות, וכל יום מקבלים רשימה של מה שהגיע זמנו, בהתאם לזמן ולכוח שיש באותו יום.

אפליקציית ווב (PWA): עובדת בדפדפן במחשב ובטלפון, ואפשר להוסיף אותה למסך הבית.

## מבנה

```
src/
  SederBabayit.Domain          ישויות וחוקים: משימה, ביצוע, משק בית, משתמש, הזמנה
  SederBabayit.Application     אלגוריתם הפריסה היומית, ספריית המשימות, שירותים, מייל יומי
  SederBabayit.Infrastructure  EF Core + PostgreSQL, Identity, שליחת מייל (SMTP), עבודת רקע
  SederBabayit.Api             ASP.NET Core Minimal API, מגיש גם את האתר (wwwroot)
tests/SederBabayit.Tests       בדיקות לאלגוריתם ולחוקי ה-Domain
web/                           React + TypeScript + react-query (Vite)
```

השרת והאתר יושבים על אותה כתובת: אין CORS, הכניסה היא cookie מסוג HttpOnly, ויש כתובת אחת בלבד שצריך לאשר אצל חברות הסינון.

### שלושה סוגי משימות

| | כל כמה זמן (`accumulating`) | בימים קבועים (`slot`) | לפי הצורך (`onDemand`) |
|---|---|---|---|
| תדירות | כל N ימים/שבועות/חודשים/שנים | ימים קבועים בשבוע | אין |
| מתי נכנסת לרשימה | כשעבר מרווח הזמן מהביצוע האחרון | בכל יום שנבחר | רק כשמוסיפים אותה ידנית |
| אם לא בוצעה | נשארת ונעשית דחופה יותר | מדלגים עליה, בלי צבירה | לא רלוונטי |

איך נבנית הרשימה היומית, ולמה המערכת בנויה כך: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). איך עובדים על הקוד: [CONTRIBUTING.md](CONTRIBUTING.md).

כשמשימות חדשות נוצרות בהקמה, "הביצוע האחרון" שלהן מפוזר לאורך המחזור של כל אחת (`SpreadBaseline`), כדי שלא הכול ייפול ביום הראשון.

## פיתוח מקומי

צריך: .NET 10 SDK, Node 22, PostgreSQL 16.

```bash
# מסד נתונים (או Postgres מקומי עם אותם פרטים)
docker run -d --name seder-db -p 5432:5432 -e POSTGRES_USER=seder -e POSTGRES_PASSWORD=seder -e POSTGRES_DB=seder postgres:16

# שרת: http://localhost:5080 (המיגרציות רצות אוטומטית בעלייה)
dotnet run --project src/SederBabayit.Api

# אתר עם טעינה חמה: http://localhost:5173 (מפנה את /api לשרת)
cd web && npm install && npm run dev

# בדיקות
dotnet test
```

בלי הגדרות SMTP, המיילים היומיים נכתבים ללוג של השרת במקום להישלח.

### מיגרציה חדשה אחרי שינוי במודל

```bash
dotnet tool restore
dotnet ef migrations add <Name> -p src/SederBabayit.Infrastructure -s src/SederBabayit.Api -o Persistence/Migrations
```

## הגדרות (משתני סביבה)

| משתנה | תיאור |
|---|---|
| `DATABASE_URL` | כתובת PostgreSQL בפורמט `postgresql://user:pass@host:5432/db`. אפשר במקומו `ConnectionStrings__Default`. |
| `PublicUrl` | הכתובת הציבורית של האתר. משמשת לקישור במייל היומי. |
| `Smtp__Host`, `Smtp__Port`, `Smtp__User`, `Smtp__Password`, `Smtp__From` | שליחת מייל דרך SMTP. |
| `PORT` | הפורט שהשרת מאזין עליו. ספקים כמו Railway מגדירים אותו לבד. |

## פריסה

ראו [docs/DEPLOY.md](docs/DEPLOY.md).

## אבטחה בקצרה

- סיסמאות נשמרות דרך ASP.NET Core Identity (גיבוב PBKDF2), עם נעילה אחרי 8 ניסיונות כושלים והגבלת קצב על כניסה והרשמה.
- כל בקשה לנתונים מסוננת לפי משק הבית של המשתמש המחובר. משימה של משק בית אחר מחזירה 404.
- הגנת CSRF: כל בקשה שמשנה נתונים חייבת לכלול את הכותרת `X-Seder: 1`. דפדפן לא שולח כותרת כזו מאתר אחר בלי CORS, והשרת לא מאפשר CORS.
- מפתחות ההצפנה של ה-cookies נשמרים במסד הנתונים, כך שפריסה חדשה לא מנתקת משתמשים.
