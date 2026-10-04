# WardrobeIQ API

Backend for **WardrobeIQ — Dress with Intelligence**, an AI-powered personal styling application.

## Overview

WardrobeIQ analyzes a user's face shape, body shape, and skin undertone, then combines that with their digital wardrobe to generate personalized, occasion-based outfit suggestions and styling guidance.

## Features

- 🔐 **Authentication** — JWT-based auth with BCrypt password hashing
- 📧 **Email Confirmation** — New accounts are confirmed through an email sent with Brevo
- 👕 **Wardrobe Management** — Full CRUD for `ClothingItem`, `Outfit`, and `WornLog`
- 📐 **Face Shape Calculator** — Measurement-based classification
- 📏 **Body Shape Calculator** — Measurement-based classification
- 🎨 **Skin Undertone Analyzer** — Photo-based analysis using Gemini vision
- 🧠 **AI Outfit Suggestions** — Occasion-based recommendations combining structured occasion types, wardrobe data, and face/body/undertone results
- 💡 **Styling Guide** — General guidance on necklines, hairstyles, sleeves, silhouettes, colors, and items to avoid
- ✅ **Reliability** — Input validation and retry logic for transient errors (e.g. AI service calls)

## Tech Stack

- **Framework:** ASP.NET Core
- **Database:** MongoDB
- **AI/Vision:** Gemini API
- **Auth:** JWT + BCrypt
- **Email:** Brevo
- **Testing:** unit and integration tests with Moq and Mongo2Go

## Getting Started

### Prerequisites

- .NET SDK (net9.0)
- MongoDB instance (local or Atlas)
- Gemini API key ([ai.google.dev](https://ai.google.dev))
- Brevo API key and a sender address verified in your Brevo account (used to send the confirmation emails)

### Setup

1. Clone the repository

```bash
   git clone https://github.com/Sandali-82/WardrobeIQ-API.git
   cd WardrobeIQ-API/WardrobeApi
```

2. Copy the example config and fill in your own values:

```bash
   cp appsettings.Example.json appsettings.Development.json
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
| `appsettings.Example.json` | ✅ Yes | Template showing the expected shape for local secrets |
| `appsettings.Development.json` | ❌ No (gitignored) | Real local secrets (Mongo connection string, JWT key, Gemini API key, Brevo API key) |

## Testing

Run the whole suite from the repository root (the folder that contains the solution file):

```bash
dotnet test
```

The project has **126 automated tests**, and all of them pass. The tests need no database, API keys, or email provider: the integration tests start a temporary MongoDB instance with Mongo2Go, and the Gemini and email services are replaced with fakes.

### Test structure

```text
WardrobeApi.Tests/
├── UnitTests/
│   ├── Controllers/       # controllers tested in isolation with Moq
│   ├── Services/          # body shape and face shape calculators
│   └── JwtServiceTests.cs
├── IntegrationTests/      # requests through the real ASP.NET Core pipeline
└── TestHelpers/           # test server setup, auth helper, fake Gemini and email services
```

### Test types

- **Unit tests**
  - The face shape and body shape calculators and the JWT service are tested directly.
  - Controllers are tested in isolation with Moq. They depend on repositories (repository pattern), so the database is replaced with a mock.
- **Integration tests**
  - Requests run through the real application pipeline against a temporary MongoDB instance (Mongo2Go), with the Gemini and email services replaced by fakes.

All six controllers are covered by integration tests, and five of them also have isolated unit tests (`AuthController` is covered by the integration tests and by the JWT service unit tests).

### Edge cases covered

- Per-user security: users can only access their own data
- Cascade deletes: removing an item also cleans up the data that refers to it
- AI hallucination filtering: AI-suggested items that are not in the user's wardrobe are discarded
- Fallback when a logged outfit has been deleted

### Manual testing

All endpoints have also been tested manually with Postman, covering the full flow: auth → wardrobe CRUD → outfit/worn-log → AI suggestions → face/body shape → undertone analysis → styling guide.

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