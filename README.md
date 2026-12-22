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

- **Framework:** ASP.NET Core (net10.0)
- **Database:** MongoDB (Atlas in production)
- **AI/Vision:** Gemini API
- **Authentication:** JWT + BCrypt
- **Image Storage:** Cloudinary
- **Email:** Brevo transactional email API
- **Hosting:** Docker on Render
- **CI:** GitHub Actions
- **Testing:** xUnit, Moq, FluentAssertions, Mongo2Go
- **Coverage:** Coverlet + ReportGenerator

### Project Structure

```text
WardrobeIQ-API/
├── .github/
│   └── workflows/              # GitHub Actions CI workflow
├── assets/
│   └── icon/                   # Application icon
├── Controllers/                # REST API endpoints
├── DTOs/                       # Data Transfer Objects
├── Models/                     # Application and database models
├── Repositories/               # Data access and repository logic
├── Services/                   # Business logic and external integrations
├── Properties/                 # Application launch settings
├── docs/
│   └── screenshots/            # Project screenshots
├── WardrobeApi.Tests/
│   ├── UnitTests/
│   │   ├── Controllers/
│   │   └── Services/
│   ├── IntegrationTests/
│   └── TestHelpers/
├── .dockerignore
├── .gitignore
├── Dockerfile
├── LICENSE.txt
├── Program.cs                  # Application entry point and configuration
├── WardrobeApi.csproj          # API project file
├── WardrobeApi.sln             # Solution file
├── appsettings.json            # Application configuration
└── appsettings.example.json    # Example configuration template
```

**Main Components**

- **Controllers:** Handle incoming HTTP requests and API responses.
- **DTOs:** Define the data transferred between clients and the API.
- **Models:** Represent application entities and database documents.
- **Repositories:** Handle database operations.
- **Services:** Contain business logic and integrations with external services.
- **WardrobeApi.Tests:** Contains unit tests, integration tests, and shared test helpers.
- **Program.cs:** Configures application services, middleware, and the API pipeline.
- **.github/workflows:** Contains the GitHub Actions continuous integration workflow.
- **docs/screenshots:** Stores project documentation screenshots.

## API Overview

| Area | Endpoints |
|---|---|
| Authentication | `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/confirm-email`, `POST /api/auth/resend-confirmation` |
| Password Management | `POST /api/auth/forgot-password`, `GET /api/auth/reset-password-redirect`, `POST /api/auth/reset-password`, `PUT /api/auth/change-password` |
| Profile & Account | `PATCH /api/auth/profile`, `POST /api/auth/request-email-change`, `GET /api/auth/confirm-email-change`, `POST /api/auth/confirm-email-change` |
| Clothing Items | `GET /api/clothingitem`, `GET /api/clothingitem/{id}`, `POST /api/clothingitem`, `PUT /api/clothingitem/{id}`, `DELETE /api/clothingitem/{id}` |
| Outfits | `GET /api/outfit`, `GET /api/outfit/{id}`, `POST /api/outfit`, `PUT /api/outfit/{id}`, `DELETE /api/outfit/{id}` |
| Worn Logs | `GET /api/wornlog`, `POST /api/wornlog`, `DELETE /api/wornlog/{id}` |
| Profile & Style Analysis | `POST /api/profile/face-shape`, `GET /api/profile/face-shape`, `POST /api/profile/body-shape`, `GET /api/profile/body-shape`, `POST /api/profile/undertone`, `GET /api/profile/undertone`, `GET /api/profile/styling-guide` |
| AI Suggestions | `GET /api/suggestion/occasion-types`, `POST /api/suggestion/occasion` |
| Image Upload | `POST /api/cloudinary/upload-signature` |

Endpoints requiring authentication use a JWT access token in the request header:

`Authorization: Bearer <token>`

Public endpoints include registration, login, email confirmation, password reset, and the password-reset redirect. Other endpoints require authentication.

When running in development, Swagger UI at `/swagger` provides interactive API documentation.

## Getting Started

### Prerequisites

- .NET SDK (net10.0)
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
  },
  "PublicApi": {
    "BaseUrl": "https://wardrobeiq-api.onrender.com"
  },
  "Cloudinary": {
    "CloudName": "YOUR_CLOUD_NAME",
    "ApiKey": "YOUR_API_KEY",
    "ApiSecret": "YOUR_API_SECRET"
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
| `appsettings.example.json` | ✅ Yes | Template showing the expected configuration structure |
| `appsettings.Development.json` | ❌ No (gitignored) | Local development configuration and secrets |

The example configuration includes:

- MongoDb — MongoDB connection string and database name
- Jwt — JWT signing key, issuer, and audience
- Gemini — Gemini API key
- EmailSettings — Brevo API key and sender details
- PublicApi — Canonical public API base URL used when generating email links
- Cloudinary — Cloudinary account credentials

## Deployment

The API is deployed to Render as a Docker container, with MongoDB Atlas as the production database.

Configure the required settings as environment variables in the Render dashboard. Use double underscores (__) for nested configuration keys.

Important configuration keys include:

```text
MongoDb__ConnectionString
Jwt__Key
Gemini__ApiKey
EmailSettings__SenderName
EmailSettings__SenderEmail
EmailSettings__BrevoApiKey
PublicApi__BaseUrl
Cloudinary__CloudName
Cloudinary__ApiKey
Cloudinary__ApiSecret
```

Set PublicApi__BaseUrl to the canonical public API URL:

```text
https://wardrobeiq-api.onrender.com
```

Notes:

- Email links use the canonical public API URL configured through `PublicApi__BaseUrl`, rather than relying on incoming request host or forwarded protocol headers.
- Render's free tier blocks outbound SMTP, which is why emails are sent through Brevo's HTTPS API. Its outbound IP address is not fixed, so IP restriction must be turned off in the Brevo account.
- Swagger and HTTPS redirection are only enabled in development.

## Continuous Integration

GitHub Actions runs the CI workflow on pushes to main and pull requests targeting main.

The workflow:

1. Checks out the repository with read-only contents permission.
2. Sets up the .NET 10 SDK.
3. Restores dependencies.
4. Builds the solution in Release configuration.
5. Runs automated tests with Coverlet code coverage collection.
6. Generates an HTML coverage report and a GitHub Actions job summary using ReportGenerator.
7. Uploads the coverage report as a workflow artifact.

Changes are merged into main through pull requests. Render deployment is configured to use main.

## Testing

Run the complete test suite from the repository root:

```bash
dotnet test WardrobeApi.Tests/WardrobeApi.Tests.csproj -c Release
```

Latest verified test results:

- 365 automated tests passed
- 0 failed
- 0 skipped
- Line coverage: 93.8%
- Branch coverage: 85.5%

Coverage is measured using Coverlet and ReportGenerator.

The automated tests do not require production database credentials, Gemini API keys, or a live email provider. Integration tests use Mongo2Go to start a temporary MongoDB instance, while Gemini and email services are replaced with test fakes.

### Test Project Structure

```text
WardrobeApi.Tests/
├── IntegrationTests/       # Tests API behavior and component interactions
├── UnitTests/
│   ├── Controllers/        # Controller unit tests
│   └── Services/           # Service unit tests
└── TestHelpers/            # Shared test utilities and test infrastructure
```

**Test Organization**

- **UnitTests/Controllers:** Tests controller actions, validation, authorization, and response handling.
- **UnitTests/Services:** Tests individual service methods and business logic.
- **IntegrationTests:** Tests API endpoints and interactions between application components, including database-related behavior.
- **TestHelpers:** Provides reusable test utilities, custom test configurations, and shared test infrastructure.

**Test Technologies**

- **xUnit:** Test framework.
- **Moq:** Mocking dependencies.
- **FluentAssertions:** Readable test assertions.
- **Mongo2Go:** MongoDB integration testing.
- **Coverlet:** Code coverage collection.
- **ReportGenerator:** Code coverage report generation.

### Test types

- **Unit tests**
  - Face shape and body shape calculators, password reset token helpers, and JWT services are tested directly.
  - Controllers are tested in isolation using Moq.
- **Integration tests**
  - Requests run through the real ASP.NET Core pipeline against a temporary MongoDB instance.
  - Gemini and email services are replaced with fakes.
  - Email flows are tested by retrieving generated links from the fake email service.

All seven controllers have corresponding integration tests and/or isolated unit tests.

### Edge cases covered

- Per-user authorization: users can only access their own data.
- Cascade deletes and related-data cleanup.
- AI hallucination filtering: suggested items that are not in the user's wardrobe are discarded.
- Fallback when a logged outfit has been deleted.
- Email confirmation: tampered, missing, expired, or reused tokens.
- Password reset: unknown-email response consistency, hashed token storage, expiration, single-use enforcement, and repeated-request protection.
- Authentication endpoint rate limiting.
- JWT token-version validation.
- Secure Cloudinary upload handling.
- AI endpoint rate limiting.
- Email links generated using the configured public API URL.

### Manual testing

The API has also been tested manually using Postman, covering authentication, wardrobe CRUD, outfits, worn logs, AI suggestions, face/body shape calculations, undertone analysis, and styling guidance.

Email confirmation and password reset flows have also been tested on a real Android device using the mobile app.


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