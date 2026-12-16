# WardrobeIQ API

<p align="center">
  <img src="assets/icon/app_icon.png" width="120" alt="WardrobeIQ app icon">
</p>

<p align="center">
  <strong>Dress with Intelligence</strong>
  <br>
  Backend API for an AI-powered personal styling application.
</p>

<p align="center">
  <img src="https://github.com/Sandali-82/WardrobeIQ-API/actions/workflows/ci.yml/badge.svg" alt="CI">
</p>


## Overview

WardrobeIQ analyzes a user's face shape, body shape, and skin undertone, then combines that with their digital wardrobe to generate personalized, occasion-based outfit suggestions and styling guidance.

## Live Demo

- **API:** https://wardrobeiq-api.onrender.com
- **Mobile app:** [WardrobeIQ-App](https://github.com/Sandali-82/WardrobeIQ-App) (Flutter)

Demo account for trying the mobile app:

| | |
|---|---|
| Email | `wardrobeiq.demo@gmail.com` |
| Password | `Wardrobeiq.demo@2026` |

Please do not change the demo account's password.

> The backend runs on a free hosting tier, so the first request after a period of inactivity can take up to a minute while the server wakes up.
>
> Confirmation and password reset emails open a page on the free `onrender.com` domain, which some browsers may flag with a safety warning. The demo account is already confirmed, so you can log in without any email.

## Features

- 🔐 **Authentication** — JWT-based auth with BCrypt password hashing
- 📧 **Email Confirmation** — New accounts are confirmed through an email sent with Brevo; the link hands the user back to the mobile app through a deep link
- 🔑 **Password Reset** — "Forgot password" emails a one-time reset link. Only a SHA-256 hash of the token is stored, tokens expire after 30 minutes and can be used once, repeated requests are rate limited, and the response is the same whether or not the email is registered
- 👕 **Wardrobe Management** — Full CRUD for `ClothingItem`, `Outfit`, and `WornLog`
- 📐 **Face Shape Calculator** — Measurement-based classification
- 📏 **Body Shape Calculator** — Measurement-based classification
- 🎨 **Skin Undertone Analyzer** — Photo-based analysis using Gemini vision
- 🧠 **AI Outfit Suggestions** — Occasion-based recommendations combining structured occasion types, wardrobe data, and face/body/undertone results
- 💡 **Styling Guide** — General guidance on necklines, hairstyles, sleeves, silhouettes, colors, and items to avoid
- ✅ **Reliability** — Input validation, and AI calls that fall back across several Gemini models with a per-model timeout when one is overloaded, slow, or out of quota

## Tech Stack

- **Framework:** ASP.NET Core (net9.0)
- **Database:** MongoDB (Atlas in production)
- **AI/Vision:** Gemini API
- **Auth:** JWT + BCrypt
- **Email:** Brevo transactional email API
- **Hosting:** Docker on Render
- **CI:** GitHub Actions
- **Testing:** xUnit, Moq, FluentAssertions, Mongo2Go

## API Overview

| Area | Endpoints |
|---|---|
| Auth | `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/confirm-email`, `POST /api/auth/forgot-password`, `POST /api/auth/reset-password`, `PATCH /api/auth/profile`, `PUT /api/auth/change-password` |
| Wardrobe | `/api/clothingitem`, `/api/outfit`, `/api/wornlog` |
| Profile | `/api/profile/face-shape`, `/api/profile/body-shape`, `/api/profile/undertone`, `/api/profile/styling-guide` |
| AI suggestions | `GET /api/suggestion/occasion-types`, `POST /api/suggestion/occasion` |

All endpoints except registration, login, email confirmation, and password reset require a JWT (`Authorization: Bearer <token>`). When running in development, Swagger UI at `/swagger` lists every endpoint.

## Getting Started

### Prerequisites

- .NET SDK (net9.0)
- MongoDB instance (local or Atlas)
- Gemini API key ([ai.google.dev](https://ai.google.dev))
- Brevo API key and a sender address verified in your Brevo account (used to send the confirmation and password reset emails)

### Setup

1. Clone the repository

```bash
git clone https://github.com/Sandali-82/WardrobeIQ-API.git
cd WardrobeIQ-API
```

2. Copy the example config and fill in your own values:

```bash
cp appsettings.example.json appsettings.Development.json
```

`appsettings.Development.json` is gitignored and never committed — it holds your real secrets locally:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*",
  "MongoDb": {
    "ConnectionString": "your-mongodb-connection-string-here",
    "DatabaseName": "WardrobeDb"
  },
  "Jwt": {
    "Key": "your-jwt-secret-key-at-least-32-characters",
    "Issuer": "WardrobeApi",
    "Audience": "WardrobeApiUsers"
  },
  "Gemini": {
    "ApiKey": "your-gemini-api-key-here"
  },
  "EmailSettings": {
    "SenderName": "WardrobeIQ Team",
    "SenderEmail": "your-sender-email-address",
    "BrevoApiKey": "your-brevo-api-key-here"
  }
}
```

3. Restore dependencies and run:

```bash
dotnet restore
dotnet run
```

4. The API will be available at `https://localhost:<port>` (see console output for the exact port), with Swagger UI at `/swagger` in development.

## Configuration Files

| File | Committed? | Purpose |
|---|---|---|
| `appsettings.json` | ✅ Yes | Base config, placeholder values only |
| `appsettings.example.json` | ✅ Yes | Template showing the expected shape for local secrets |
| `appsettings.Development.json` | ❌ No (gitignored) | Real local secrets (Mongo connection string, JWT key, Gemini API key, Brevo API key) |

## Deployment

The API is deployed to Render as a Docker container, with MongoDB Atlas as the database. Secrets are set as environment variables on the host instead of files, using double underscores for nested settings:

```text
MongoDb__ConnectionString
Jwt__Key
Gemini__ApiKey
EmailSettings__BrevoApiKey
```

Notes:

- Render terminates HTTPS at its proxy and forwards plain HTTP to the container, so the app reads the forwarded headers. This makes the links in emails use `https`.
- Render's free tier blocks outbound SMTP, which is why emails are sent through Brevo's HTTPS API. Its outbound IP address is not fixed, so IP restriction must be turned off in the Brevo account.
- Swagger and HTTPS redirection are only enabled in development.

## Continuous Integration

Every push and pull request runs `dotnet build` and `dotnet test` in GitHub Actions. Changes reach `main` through pull requests, and the deployment to Render happens from `main`.

## Testing

Run the whole suite from the repository root (the folder that contains the solution file):

```bash
dotnet test
```

The project has **254 automated tests**, and all of them pass. Line coverage of the API code is **91%** and branch coverage is **82%** (measured with Coverlet and ReportGenerator). The tests need no database, API keys, or email provider: the integration tests start a temporary MongoDB instance with Mongo2Go, and the Gemini and email services are replaced with fakes.(measured with Coverlet and ReportGenerator; the HTML report is attached to every CI run).


### Test structure

```text
WardrobeApi.Tests/
├── UnitTests/
│   ├── Controllers/       # controllers tested in isolation with Moq
│   ├── Services/          # body shape and face shape calculators, password reset token
│   └── JwtServiceTests.cs
├── IntegrationTests/      # requests through the real ASP.NET Core pipeline
└── TestHelpers/           # test server setup, auth helper, fake Gemini and email services
```

### Test types

- **Unit tests**
  - The face shape and body shape calculators, the password reset token helper, and the JWT service are tested directly.
  - Controllers are tested in isolation with Moq. They depend on repositories (repository pattern), so the database is replaced with a mock.
- **Integration tests**
  - Requests run through the real application pipeline against a temporary MongoDB instance (Mongo2Go), with the Gemini and email services replaced by fakes.
  - The email flows are tested end to end by reading the emailed link from the fake email service, exactly as a user would read it from their inbox.

All six controllers are covered by both integration tests and isolated unit tests.

### Edge cases covered

- Per-user security: users can only access their own data
- Cascade deletes: removing an item also cleans up the data that refers to it
- AI hallucination filtering: AI-suggested items that are not in the user's wardrobe are discarded
- Fallback when a logged outfit has been deleted
- Email confirmation: tampered, missing, or reused links, and registration still succeeding when the email provider is down
- Password reset: unknown emails get the same answer as registered ones, tokens are stored only as hashes, expired and reused tokens are rejected, a token issued for one user cannot reset another, and repeated requests do not send repeated emails
- Emailed links use `https` when the hosting proxy forwards it

### Manual testing

All endpoints have also been tested manually with Postman, covering the full flow: auth → wardrobe CRUD → outfit/worn-log → AI suggestions → face/body shape → undertone analysis → styling guide. The email confirmation and password reset flows were also tried on a real Android device with the mobile app.


## Screenshots

### Authentication

| Login Screen | Register Screen | Forgot Password |
|:---:|:---:|:---:|
| <img src="docs/screenshots/Login_screen.jpeg" width="180"> | <img src="docs/screenshots/Register_screen.jpeg" width="180"> | <img src="docs/screenshots/Forgot_password.jpeg" width="180"> |

### AI-Powered Style Analysis

| Face Shape Analysis | Body Shape Analysis |
|:---:|:---:|
| <img src="docs/screenshots/Face_shape_calculator.jpeg" width="180"> | <img src="docs/screenshots/Body_shape_calculator.jpeg" width="180"> |

| Skin Undertone Analysis | My Style Profile |
|:---:|:---:|
| <img src="docs/screenshots/Skin_undertone_analyzer.jpeg" width="180"> | <img src="docs/screenshots/My_style_profile.jpeg" width="180"> |

| Personalized Style Guide | AI Outfit Suggestions |
|:---:|:---:|
| <img src="docs/screenshots/AI_powered_style_guide.jpeg" width="180"> | <img src="docs/screenshots/AI_outfit_suggestion.jpeg" width="180"> |

### Digital Wardrobe & Outfit Management

| My Wardrobe | My Outfits |
|:---:|:---:|
| <img src="docs/screenshots/My_wardrobe_screen.jpeg" width="180"> | <img src="docs/screenshots/My_outfits.jpeg" width="180"> |

| Selected Outfit | Outfit Calendar |
|:---:|:---:|
| <img src="docs/screenshots/My_outfit_selected.jpeg" width="180"> | <img src="docs/screenshots/Outfit_calendar.jpeg" width="180"> |


## Related Repositories

- 📱 **Mobile app (Flutter):** [WardrobeIQ-App](https://github.com/Sandali-82/WardrobeIQ-App)

## License

MIT License

Copyright (c) 2026 Sandali Kodippili

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.