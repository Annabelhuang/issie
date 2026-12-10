
module main (
	A,
	B,
	Y);

input bit A;
input bit B;
output bit Y;
wire AND_GATE;

assign AND_GATE = A & B;
assign Y = AND_GATE;



endmodule
