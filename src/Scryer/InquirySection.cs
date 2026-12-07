namespace Scryer;

// Retained for the inspect-inquiry package API.
public sealed record InquirySection(string Path, string Heading, double Score, string? Salience, bool InvalidSalience);
